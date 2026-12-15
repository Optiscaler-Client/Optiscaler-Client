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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services.Installation;

/// <summary>
/// All manifest/backup-store decisions of one install: committing, rolling back, and deciding
/// whether the external backup is still the only copy of a user's original files. Uses
/// <see cref="BackupStoreService"/> and <see cref="RestoreSafety"/>; no backup logic is duplicated.
/// </summary>
public interface IBackupRestoreCoordinator
{
    InstallationManifest? LoadManifest(string storeKey);
    void SaveManifest(string storeKey, InstallationManifest manifest);
    bool BackupFile(string storeKey, string gameDir, string relativePath);
    bool RestoreFile(string storeKey, string gameDir, string relativePath, string? backupRelativePath = null);
    bool HasValidBackup(string storeKey);
    void DeleteBackup(string storeKey);
    string GetBackupRoot(string storeKey);
    string GetFilesDir(string storeKey);
    IReadOnlyList<string> FindResiduesInGameDir(string gameDir, IEnumerable<string> knownArtifactNames, IEnumerable<string> cacheDirs);
    RollbackResult RollbackFailedInstall(string gameDir, string backupDir, InstallationManifest manifest);

    /// <summary>Undoes a failed install, restores a prior committed manifest when updating, and
    /// keeps the backup store whenever any original could not be restored.</summary>
    void Rollback(InstallationContext context, Exception failure);
}

public sealed class BackupRestoreCoordinator : IBackupRestoreCoordinator
{
    private readonly IDiagnosticSink _diagnostics = AppServices.Diagnostics;

    private readonly BackupStoreService _store;

    public BackupRestoreCoordinator(BackupStoreService? store = null, IDiagnosticSink? diagnostics = null)
    {
        _store = store ?? AppServices.Backups;
        _diagnostics = diagnostics ?? AppServices.Diagnostics;
    }

    public InstallationManifest? LoadManifest(string storeKey) => _store.LoadManifest(storeKey);
    public void SaveManifest(string storeKey, InstallationManifest manifest) => _store.SaveManifest(storeKey, manifest);
    public bool BackupFile(string storeKey, string gameDir, string relativePath) => _store.BackupFile(storeKey, gameDir, relativePath);

    public bool RestoreFile(string storeKey, string gameDir, string relativePath, string? backupRelativePath = null) =>
        _store.RestoreFile(storeKey, gameDir, relativePath, backupRelativePath);

    public bool HasValidBackup(string storeKey) => _store.HasValidBackup(storeKey);
    public void DeleteBackup(string storeKey) => _store.DeleteBackup(storeKey);
    public string GetBackupRoot(string storeKey) => _store.GetBackupRoot(storeKey);
    public string GetFilesDir(string storeKey) => _store.GetFilesDir(storeKey);

    public IReadOnlyList<string> FindResiduesInGameDir(string gameDir, IEnumerable<string> knownArtifactNames, IEnumerable<string> cacheDirs) =>
        _store.FindResiduesInGameDir(gameDir, knownArtifactNames, cacheDirs);

    public RollbackResult RollbackFailedInstall(string gameDir, string backupDir, InstallationManifest manifest)
    {
        var result = new RollbackResult();

        foreach (var relativePath in InstallationManifestHelper.GetSafeRelativePaths(
                     manifest.FilesCreated.Select(f => f.RelativePath)))
        {
            var fullPath = Path.Combine(gameDir, relativePath);
            if (!System.IO.File.Exists(fullPath))
                continue;

            try
            {
                System.IO.File.Delete(fullPath);
                result.Deleted++;
            }
            catch (Exception ex)
            {
                result.FailedPaths.Add(relativePath);
                _diagnostics.Log($"[Install] Rollback could not delete '{relativePath}': {ex.Message}");
            }
        }

        foreach (var record in manifest.FilesOverwritten)
        {
            if (!record.ExistedBefore)
                continue;

            if (!InstallationManifestHelper.IsSafeRelativePath(record.RelativePath))
            {
                result.FailedPaths.Add(record.RelativePath);
                _diagnostics.Log($"[Install] Rollback refused unsafe path '{record.RelativePath}'.");
                continue;
            }

            if (InstallationFileOps.TryRestoreFromBackup(gameDir, backupDir, record.RelativePath, record.BackupRelativePath))
            {
                result.Restored++;
            }
            else
            {
                result.FailedPaths.Add(record.RelativePath);
                _diagnostics.Log($"[Install] Rollback could not restore '{record.RelativePath}' from backup.");
            }
        }

        if (manifest.FilesCreated.Count == 0)
        {
            foreach (var rel in InstallationManifestHelper.GetSafeRelativePaths(manifest.InstalledFiles)
                         .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var fullPath = Path.Combine(gameDir, rel);
                if (!System.IO.File.Exists(fullPath))
                    continue;

                try
                {
                    System.IO.File.Delete(fullPath);
                    result.Deleted++;
                }
                catch (Exception ex)
                {
                    result.FailedPaths.Add(rel);
                    _diagnostics.Log($"[Install] Rollback could not delete '{rel}': {ex.Message}");
                }
            }
        }

        if (manifest.FilesOverwritten.Count == 0)
        {
            foreach (var rel in InstallationManifestHelper.GetSafeRelativePaths(manifest.BackedUpFiles)
                         .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (InstallationFileOps.TryRestoreFromBackup(gameDir, backupDir, rel, rel))
                {
                    result.Restored++;
                }
                else
                {
                    result.FailedPaths.Add(rel);
                    _diagnostics.Log($"[Install] Rollback could not restore '{rel}' from the legacy backup list.");
                }
            }
        }

        return result;
    }

    public void Rollback(InstallationContext context, Exception failure)
    {
        var gameDir = context.GameDir;
        var storeKey = context.StoreKey;
        var manifest = context.Manifest;

        _diagnostics.Log($"[Install] Installation failed. Starting rollback. Error: {failure.Message}");

        manifest.OperationStatus = "failed";
        manifest.FinishedAtUtc = DateTime.UtcNow.ToString("O");
        SaveManifest(storeKey, manifest);

        var backupFilesDir = GetFilesDir(storeKey);
        var rollbackSummary = RollbackFailedInstall(gameDir, backupFilesDir, manifest);
        var journalSummary = context.Journal.Rollback();
        _diagnostics.Log($"[Install] Rollback completed. Restored={rollbackSummary.Restored}, Deleted={rollbackSummary.Deleted}, Failed={rollbackSummary.FailedPaths.Count}");
        _diagnostics.Log($"[Install] Transaction rollback completed. Restored={journalSummary.Restored}, Deleted={journalSummary.Deleted}, DirectoriesRemoved={journalSummary.DirectoriesRemoved}, Failed={journalSummary.FailedPaths.Count}");

        // An update must leave the previous committed installation fully usable.
        // For a new install, discard the transient external backup only when every original
        // was restored; otherwise the backup is the only copy left on disk.
        if (context.PriorManifest != null)
        {
            SaveManifest(storeKey, context.PriorManifest);
            _diagnostics.Log("[Install] Restored the previous committed installation manifest after failed update.");
        }
        else if (failure is OperationCanceledException)
        {
            // Cancellation is an intentional stop, not a completed restore: keep the backup as a
            // recovery copy even though the journal restored everything it could.
            _diagnostics.Log("[Install] Backup store KEPT after cancellation.");
        }
        else if (RestoreSafety.CanDeleteBackup(rollbackSummary.FailedPaths) &&
                 RestoreSafety.CanDeleteBackup(journalSummary.FailedPaths))
        {
            DeleteBackup(storeKey);
        }
        else
        {
            _diagnostics.Log($"[Install] Backup store KEPT after failed rollback: {string.Join(", ", rollbackSummary.FailedPaths.Concat(journalSummary.FailedPaths))}");
        }
    }
}
