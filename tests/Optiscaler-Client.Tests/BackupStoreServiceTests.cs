using System.Text.Json;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>
/// Filesystem-level safety net for the backup store: this is the only copy of a game's original
/// files, so a wrong path or a half-written manifest can make an installation unrecoverable.
/// </summary>
public sealed class BackupStoreServiceTests : IDisposable
{
    private readonly TempDirectoryFixture _fixture = new("backup-store");

    private string NewGameDir(string label) => _fixture.NewDir(label);

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void BackupThenRestore_OverwritesGameFileWithOriginalContent()
    {
        var gameDir = NewGameDir("roundtrip");
        var original = Path.Combine(gameDir, "dxgi.dll");
        File.WriteAllText(original, "ORIGINAL");

        var store = new BackupStoreService();
        Assert.True(store.BackupFile(gameDir, gameDir, "dxgi.dll"));
        Assert.True(File.Exists(Path.Combine(store.GetFilesDir(gameDir), "dxgi.dll")));

        File.WriteAllText(original, "MODDED");
        Assert.True(store.RestoreFile(gameDir, gameDir, "dxgi.dll"));
        Assert.Equal("ORIGINAL", File.ReadAllText(original));
    }

    [Fact]
    public void RestoreFile_UsesExplicitBackupRelativePath()
    {
        var gameDir = NewGameDir("alt-source");
        File.WriteAllText(Path.Combine(gameDir, "saved.bin"), "ORIGINAL");

        var store = new BackupStoreService();
        Assert.True(store.BackupFile(gameDir, gameDir, "saved.bin"));

        Assert.True(store.RestoreFile(gameDir, gameDir, "installed.bin", "saved.bin"));
        Assert.Equal("ORIGINAL", File.ReadAllText(Path.Combine(gameDir, "installed.bin")));
    }

    [Fact]
    public void BackupAndRestore_RejectPathsEscapingTheGameDirectory()
    {
        var gameDir = NewGameDir("traversal");
        var outside = Path.GetFullPath(Path.Combine(gameDir, "..", $"optic-outside-{Guid.NewGuid():N}.dll"));
        try
        {
            File.WriteAllText(outside, "SECRET");
            var store = new BackupStoreService();

            Assert.False(store.BackupFile(gameDir, gameDir, "../" + Path.GetFileName(outside)));
            Assert.False(store.RestoreFile(gameDir, gameDir, "../" + Path.GetFileName(outside)));

            Assert.Equal("SECRET", File.ReadAllText(outside));
            var filesDir = store.GetFilesDir(gameDir);
            Assert.False(Directory.Exists(filesDir) &&
                         Directory.EnumerateFiles(filesDir, "*", SearchOption.AllDirectories).Any());
        }
        finally
        {
            if (File.Exists(outside)) File.Delete(outside);
        }
    }

    [PlatformFact(TestPlatform.Unix, "Creating symlinks can require elevated rights on Windows.")]
    public void BackupAndRestore_RefuseLinksThatCrossTheirRoots()
    {
        var gameDir = NewGameDir("symlink-roots");
        var outside = Path.Combine(_fixture.Root, "outside-target.dll");
        File.WriteAllText(outside, "SECRET");
        var linkInGame = Path.Combine(gameDir, "linked.dll");

        try
        {
            File.CreateSymbolicLink(linkInGame, outside);

            var store = new BackupStoreService();
            Assert.False(store.BackupFile(gameDir, gameDir, "linked.dll"));
            Assert.False(store.RestoreFile(gameDir, gameDir, "linked.dll"));
            Assert.Equal("SECRET", File.ReadAllText(outside));
        }
        finally
        {
            if (new FileInfo(linkInGame).LinkTarget != null)
                File.Delete(linkInGame);
            File.Delete(outside);
        }
    }

    [Fact]
    public void HasValidBackup_AcceptsOnlyCommittedParseableManifests()
    {
        var gameDir = NewGameDir("manifest-state");
        var store = new BackupStoreService();

        Assert.False(store.HasValidBackup(gameDir)); // no manifest at all

        store.SaveManifest(gameDir, new InstallationManifest { OperationStatus = "in_progress" });
        Assert.False(store.HasValidBackup(gameDir));

        store.SaveManifest(gameDir, new InstallationManifest { OperationStatus = "failed" });
        Assert.False(store.HasValidBackup(gameDir));

        store.SaveManifest(gameDir, new InstallationManifest { OperationStatus = "COMMITTED" });
        Assert.True(store.HasValidBackup(gameDir));

        File.WriteAllText(store.GetManifestPath(gameDir), "{ not json");
        Assert.False(store.HasValidBackup(gameDir));
    }

    [Fact]
    public void SaveManifest_WritesAtomicallyAndReplacesPreviousVersion()
    {
        var gameDir = NewGameDir("atomic-manifest");
        var store = new BackupStoreService();

        store.SaveManifest(gameDir, new InstallationManifest { OptiscalerVersion = "old" });
        store.SaveManifest(gameDir, new InstallationManifest { OptiscalerVersion = "new" });

        var manifestPath = store.GetManifestPath(gameDir);
        Assert.False(File.Exists(manifestPath + ".tmp"));
        Assert.Equal("new", store.LoadManifest(gameDir)!.OptiscalerVersion);
        Assert.DoesNotContain("old", File.ReadAllText(manifestPath));
    }

    [Fact]
    public void DeleteBackup_RemovesOnlyTheRequestedGamesStore()
    {
        var first = NewGameDir("delete-first");
        var second = NewGameDir("delete-second");
        var store = new BackupStoreService();

        store.SaveManifest(first, new InstallationManifest());
        store.SaveManifest(second, new InstallationManifest());

        store.DeleteBackup(first);

        Assert.False(store.HasValidBackup(first));
        Assert.True(store.HasValidBackup(second));
    }

    [Fact]
    public void FindBackupDirUnder_SkipsComponentRecordsAndMatchesNestedInstallDirectory()
    {
        var gameRoot = NewGameDir("reverse-nested");
        var realInstallDir = Path.Combine(gameRoot, "bin");
        var componentInstallDir = Path.Combine(realInstallDir, "deeper");
        Directory.CreateDirectory(componentInstallDir);
        var store = new BackupStoreService();

        // A standalone component record sits deeper in the same tree and must never win.
        store.SaveManifest(Path.Combine(gameRoot, "component-store"), new InstallationManifest
        {
            OperationStatus = "committed",
            ComponentId = "dlssg_sm86",
            InstalledGameDirectory = componentInstallDir
        });
        Assert.Null(store.FindBackupDirUnder(gameRoot));

        store.SaveManifest(realInstallDir, new InstallationManifest
        {
            OperationStatus = "committed",
            InstalledGameDirectory = realInstallDir
        });

        Assert.Equal(Path.GetFullPath(realInstallDir), store.FindBackupDirUnder(gameRoot));
    }

    [Fact]
    public void FindBackupDirUnder_DoesNotMatchSiblingWithSharedPathPrefix()
    {
        var root = NewGameDir("reverse-prefix");
        // Must literally share root's path prefix (root + "-evil"), otherwise the containment
        // check passes trivially and this test proves nothing.
        var sibling = root + "-evil";
        Directory.CreateDirectory(sibling);
        var store = new BackupStoreService();

        store.SaveManifest(sibling, new InstallationManifest
        {
            OperationStatus = "committed",
            InstalledGameDirectory = sibling
        });

        Assert.Null(store.FindBackupDirUnder(root));
    }

    [Fact]
    public void MigrateFromLegacy_CopiesTrackedFilesAndIgnoresUnsafeManifestPaths()
    {
        var gameDir = NewGameDir("migrate-target");
        var legacyDir = NewGameDir("migrate-legacy");
        var outside = Path.GetFullPath(Path.Combine(legacyDir, "..", $"optic-outside-{Guid.NewGuid():N}.dll"));
        try
        {
            File.WriteAllText(Path.Combine(legacyDir, "dxgi.dll"), "ORIGINAL");
            File.WriteAllText(outside, "SECRET");

            var manifest = new InstallationManifest
            {
                OperationStatus = "committed",
                InstalledGameDirectory = gameDir,
                BackedUpFiles = { "dxgi.dll", "../" + Path.GetFileName(outside) }
            };
            var legacyManifest = Path.Combine(legacyDir, "optiscaler_manifest.json");
            File.WriteAllText(legacyManifest, JsonSerializer.Serialize(manifest));

            var store = new BackupStoreService();
            Assert.True(store.MigrateFromLegacy(legacyManifest));

            Assert.Equal("ORIGINAL", File.ReadAllText(Path.Combine(store.GetFilesDir(gameDir), "dxgi.dll")));
            Assert.False(File.Exists(Path.Combine(store.GetFilesDir(gameDir), Path.GetFileName(outside))));
            Assert.Equal("SECRET", File.ReadAllText(outside));
            Assert.Equal("legacy_v1", store.LoadManifest(gameDir)!.MigrationSource);

            // Idempotent: a second run must not corrupt the migrated copy.
            Assert.True(store.MigrateFromLegacy(legacyManifest));
            Assert.Equal("ORIGINAL", File.ReadAllText(Path.Combine(store.GetFilesDir(gameDir), "dxgi.dll")));
        }
        finally
        {
            if (File.Exists(outside)) File.Delete(outside);
        }
    }

    [Fact]
    public void FindResiduesInGameDir_NeverReportsPathsOutsideTheGameDirectory()
    {
        var gameDir = NewGameDir("residue-traversal");
        var cacheDir = NewGameDir("residue-cache");
        var outside = Path.GetFullPath(Path.Combine(gameDir, "..", $"optic-outside-{Guid.NewGuid():N}.dll"));
        try
        {
            File.WriteAllText(outside, "SHARED-CONTENT");
            File.WriteAllText(Path.Combine(cacheDir, "cached.dll"), "SHARED-CONTENT");

            var store = new BackupStoreService();
            var residues = store.FindResiduesInGameDir(
                gameDir, ["../" + Path.GetFileName(outside), "OptiScaler.dll"], [cacheDir]);

            Assert.DoesNotContain("../" + Path.GetFileName(outside), residues);
            Assert.DoesNotContain("OptiScaler.dll", residues); // file isn't actually there
        }
        finally
        {
            if (File.Exists(outside)) File.Delete(outside);
        }
    }
}
