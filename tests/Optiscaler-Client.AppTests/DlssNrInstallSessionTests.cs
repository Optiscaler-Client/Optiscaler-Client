// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using OptiscalerClient.Services;
using OptiscalerClient.Services.DlssNr;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests;

/// <summary>Manifest round-trip for the shared install session: the manifest must record exactly
/// what an install changed, and uninstall must only delete what it created and restore originals.
/// A failed restore must keep the backup store, because it is the only copy of the original.</summary>
public class DlssNrInstallSessionTests
{
    private const string StagedExe = "dlssnr_on_amd_setup.exe";
    private const string NvngxDll = "nvngx_dlssnr.dll";
    private const string Marker = "dlssnr_on_amd_weights.bin";
    private const string PassGlob = "dlssnr_amd_pass*.dll";
    private const string DumpGlob = "dlssnr_*.raw";

    private static readonly string[] RuntimeArtifacts =
        { "dlssnr_on_amd.log", "amd_presr.log", "amd_bridge.log", "dlssnr_on_amd.ini", Marker };

    private static ModInstallSession Begin(string gameDir, BackupStoreService store)
        => ModInstallSession.Create(gameDir, gameDir + "::dlssnr", StagedExe, NvngxDll,
            store, NullDiagnosticSink.Instance);

    private static DlssNrRestoreOutcome Restore(string gameDir, BackupStoreService store)
        => ModInstallSession.RestoreFromManifest(gameDir, gameDir + "::dlssnr", store,
            NullDiagnosticSink.Instance, RuntimeArtifacts, PassGlob, DumpGlob);

    [Fact]
    public void SaveManifest_RecordsCreatedAndOverwrittenFiles_ThenRestoreRoundTrips()
    {
        using var fixture = new TempDirectoryFixture("dlssnr-roundtrip");
        var gameDir = fixture.NewDir("game");
        var dllPath = Path.Combine(gameDir, "game.dll");
        File.WriteAllText(dllPath, "original");
        var store = new BackupStoreService();

        var session = Begin(gameDir, store);
        Assert.True(File.Exists(Path.Combine(store.GetFilesDir(gameDir + "::dlssnr"), "game.dll")));

        File.WriteAllText(Path.Combine(gameDir, StagedExe), "setup");
        File.WriteAllText(Path.Combine(gameDir, Marker), "weights");
        File.WriteAllText(Path.Combine(gameDir, "created.dll"), "new proxy");
        File.WriteAllText(dllPath, "replaced");
        File.WriteAllText(Path.Combine(gameDir, "dlssnr_on_amd.log"), "runtime log");

        Assert.True(session.IsMarkerFromThisSession(Marker));
        session.SaveManifest();

        var manifest = store.LoadManifest(gameDir + "::dlssnr");
        Assert.NotNull(manifest);
        Assert.Equal("committed", manifest!.OperationStatus);
        Assert.Equal(gameDir, manifest.InstalledGameDirectory);
        Assert.False(manifest.IncludesOptiscaler);
        Assert.False(string.IsNullOrWhiteSpace(manifest.StartedAtUtc));
        Assert.False(string.IsNullOrWhiteSpace(manifest.FinishedAtUtc));
        Assert.Contains(manifest.FilesCreated, f => f.RelativePath == StagedExe);
        Assert.Contains(manifest.FilesCreated, f => f.RelativePath == Marker);
        Assert.Contains(manifest.FilesCreated, f => f.RelativePath == "created.dll");
        Assert.Contains(manifest.FilesOverwritten, f => f.RelativePath == "game.dll");

        var outcome = Restore(gameDir, store);

        Assert.Empty(outcome.FailedRestores);
        Assert.False(outcome.BackupRetained);
        Assert.False(File.Exists(Path.Combine(gameDir, StagedExe)));
        Assert.False(File.Exists(Path.Combine(gameDir, "created.dll")));
        Assert.False(File.Exists(Path.Combine(gameDir, Marker)));
        Assert.False(File.Exists(Path.Combine(gameDir, "dlssnr_on_amd.log")));
        Assert.Equal("original", File.ReadAllText(dllPath));
        Assert.False(Directory.Exists(store.GetBackupRoot(gameDir + "::dlssnr")));
    }

    [Fact]
    public void MarkerFromPreviousRun_IsRejected_UntilTheInstallRewritesIt()
    {
        using var fixture = new TempDirectoryFixture("dlssnr-marker");
        var gameDir = fixture.NewDir("game");
        var markerPath = Path.Combine(gameDir, Marker);
        File.WriteAllText(markerPath, "leftover from an earlier install");
        var store = new BackupStoreService();

        var session = Begin(gameDir, store);
        Assert.False(session.IsMarkerFromThisSession(Marker));

        File.WriteAllText(markerPath, "fresh weights produced by this run");
        Assert.True(session.IsMarkerFromThisSession(Marker));
    }

    [Fact]
    public void FailedRestore_KeepsTheBackupStoreAndReportsTheFailedPath()
    {
        using var fixture = new TempDirectoryFixture("dlssnr-keep-backup");
        var gameDir = fixture.NewDir("game");
        var dllPath = Path.Combine(gameDir, "game.dll");
        File.WriteAllText(dllPath, "original");
        var store = new BackupStoreService();
        var storeKey = gameDir + "::dlssnr";

        var session = Begin(gameDir, store);
        File.WriteAllText(Path.Combine(gameDir, StagedExe), "setup");
        File.WriteAllText(Path.Combine(gameDir, Marker), "weights");
        File.WriteAllText(dllPath, "replaced");
        session.SaveManifest();

        // Simulate a locked/corrupt backup: the only copy of the original is gone, so uninstall
        // must not delete the store or pretend the restore succeeded.
        var backedUpDll = Path.Combine(store.GetFilesDir(storeKey), "game.dll");
        Assert.True(File.Exists(backedUpDll));
        File.Delete(backedUpDll);

        var outcome = Restore(gameDir, store);

        Assert.Contains("game.dll", outcome.FailedRestores);
        Assert.True(outcome.BackupRetained);
        Assert.False(File.Exists(Path.Combine(gameDir, StagedExe)));
        Assert.True(Directory.Exists(store.GetBackupRoot(storeKey)));
        Assert.NotNull(store.LoadManifest(storeKey));
    }

    [Fact]
    public void RestoreWithoutManifest_StillSweepsRuntimeArtifacts()
    {
        using var fixture = new TempDirectoryFixture("dlssnr-sweep");
        var gameDir = fixture.NewDir("game");
        File.WriteAllText(Path.Combine(gameDir, "dlssnr_on_amd.log"), "log");
        File.WriteAllText(Path.Combine(gameDir, "dlssnr_amd_pass0.dll"), "pass");
        File.WriteAllText(Path.Combine(gameDir, "dlssnr_frame.raw"), "dump");
        File.WriteAllText(Path.Combine(gameDir, "game.dll"), "untouched");
        var store = new BackupStoreService();

        var outcome = Restore(gameDir, store);

        Assert.Empty(outcome.FailedRestores);
        Assert.False(File.Exists(Path.Combine(gameDir, "dlssnr_on_amd.log")));
        Assert.False(File.Exists(Path.Combine(gameDir, "dlssnr_amd_pass0.dll")));
        Assert.False(File.Exists(Path.Combine(gameDir, "dlssnr_frame.raw")));
        Assert.Equal("untouched", File.ReadAllText(Path.Combine(gameDir, "game.dll")));
    }
}
