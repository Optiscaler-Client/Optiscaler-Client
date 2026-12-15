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

using System;
using System.IO;
using System.Text.Json;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

public sealed class BackupStoreServiceEdgeTests : IDisposable
{
    private readonly TempDirectoryFixture _fixture = new("backup-edge");

    private string NewDir(string label) => _fixture.NewDir(label);

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void FindBackupDirUnder_RejectsEmptyInvalidAndUncommittedRecords()
    {
        var store = new BackupStoreService();

        Assert.Null(store.FindBackupDirUnder(""));
        Assert.Null(store.FindBackupDirUnder("bad\0path"));

        var gameDir = NewDir("uncommitted");
        store.SaveManifest(gameDir, new InstallationManifest { OperationStatus = "in_progress" });
        Assert.Null(store.FindBackupDirUnder(gameDir));
    }

    [PlatformFact(TestPlatform.Unix, "NTFS is case-insensitive by design.")]
    public void FindBackupDirUnder_UsesPlatformCaseSensitiveMatching()
    {
        var root = NewDir("case-root");
        var installed = Path.Combine(root, "Installed");
        Directory.CreateDirectory(installed);
        var store = new BackupStoreService();
        store.SaveManifest(installed, new InstallationManifest
        {
            OperationStatus = "committed",
            InstalledGameDirectory = installed
        });

        var wrongCaseRoot = Path.Combine(Path.GetDirectoryName(root)!,
            Path.GetFileName(root).ToUpperInvariant());

        Assert.Equal(installed, store.FindBackupDirUnder(root));
        Assert.Null(store.FindBackupDirUnder(wrongCaseRoot));
    }

    [Fact]
    public void LoadManifest_ReturnsNullForMissingAndCorruptManifests()
    {
        var store = new BackupStoreService();
        var missing = NewDir("missing-manifest");
        var corrupt = NewDir("corrupt-manifest");
        store.SaveManifest(corrupt, new InstallationManifest());
        File.WriteAllText(store.GetManifestPath(corrupt), "{ not json");

        Assert.Null(store.LoadManifest(missing));
        Assert.Null(store.LoadManifest(corrupt));
    }

    [Fact]
    public void BackupAndRestore_ReturnFalseWhenSourceFileIsAbsent()
    {
        var gameDir = NewDir("missing-source");
        var store = new BackupStoreService();

        Assert.False(store.BackupFile(gameDir, gameDir, "absent.dll"));
        Assert.False(store.RestoreFile(gameDir, gameDir, "absent.dll"));
    }

    [Fact]
    public void RestoreFile_CreatesMissingDestinationDirectories()
    {
        var gameDir = NewDir("nested-destination");
        File.WriteAllText(Path.Combine(gameDir, "saved.bin"), "ORIGINAL");
        var store = new BackupStoreService();
        Assert.True(store.BackupFile(gameDir, gameDir, "saved.bin"));

        Assert.True(store.RestoreFile(gameDir, gameDir, Path.Combine("deep", "nested", "installed.bin"), "saved.bin"));
        Assert.Equal("ORIGINAL", File.ReadAllText(Path.Combine(gameDir, "deep", "nested", "installed.bin")));
    }

    [Fact]
    public void FindResiduesInGameDir_ReportsKnownNamesAndHashMatches()
    {
        var gameDir = NewDir("residues");
        var cacheDir = NewDir("residue-cache");
        File.WriteAllText(Path.Combine(gameDir, "OptiScaler.dll"), "known name");
        File.WriteAllText(Path.Combine(cacheDir, "cached.dll"), "SHARED-CONTENT");
        File.WriteAllText(Path.Combine(gameDir, "renamed.dll"), "SHARED-CONTENT");
        var store = new BackupStoreService();

        var residues = store.FindResiduesInGameDir(
            gameDir, ["OptiScaler.dll", "renamed.dll", "absent.dll"], [cacheDir]);

        Assert.Contains("OptiScaler.dll", residues);
        Assert.Contains("renamed.dll", residues);
        Assert.DoesNotContain("absent.dll", residues);
    }

    [Fact]
    public void MigrateFromLegacy_RejectsMissingCorruptAndNullManifests()
    {
        var store = new BackupStoreService();
        var legacyDir = NewDir("legacy-invalid");
        var missing = Path.Combine(legacyDir, "missing.json");
        var corrupt = Path.Combine(legacyDir, "corrupt.json");
        var nullJson = Path.Combine(legacyDir, "null.json");
        File.WriteAllText(corrupt, "{ not json");
        File.WriteAllText(nullJson, "null");

        Assert.False(store.MigrateFromLegacy(missing));
        Assert.False(store.MigrateFromLegacy(corrupt));
        Assert.False(store.MigrateFromLegacy(nullJson));
    }

    [Fact]
    public void MigrateFromLegacy_CopiesFilesOverwrittenUsingTheirBackupPath()
    {
        var gameDir = NewDir("migrate-overwritten");
        var legacyDir = NewDir("migrate-overwritten-legacy");
        File.WriteAllText(Path.Combine(legacyDir, "dxgi.original.dll"), "ORIGINAL");
        var manifest = new InstallationManifest
        {
            OperationStatus = "committed",
            InstalledGameDirectory = gameDir,
            FilesOverwritten =
            {
                new ManifestFileRecord
                {
                    RelativePath = "dxgi.dll",
                    BackupRelativePath = "dxgi.original.dll"
                }
            }
        };
        var legacyManifest = Path.Combine(legacyDir, "optiscaler_manifest.json");
        File.WriteAllText(legacyManifest, JsonSerializer.Serialize(manifest));
        var store = new BackupStoreService();

        Assert.True(store.MigrateFromLegacy(legacyManifest));
        Assert.Equal("ORIGINAL", File.ReadAllText(Path.Combine(store.GetFilesDir(gameDir), "dxgi.original.dll")));
    }
}
