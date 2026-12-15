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
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services.Installation;

/// <summary>The two backup-aware copy shapes used by the install steps and by the FSR4 swap /
/// extras flows. Both delegate backup/restore to <see cref="IBackupRestoreCoordinator"/>.</summary>
public static class InstallationFileCopier
{
    /// <summary>Installs a single file with the standard backup/before-overwrite tracking used by
    /// the Fakenvapi, NukemFG and HelixSR steps.</summary>
    public static void InstallFileWithBackupTracking(
        IBackupRestoreCoordinator backups, InstallationManifest manifest, string storeKey, string gameDir,
        string sourcePath, string destPath, string relativePath, ITransactionJournal rollbackJournal,
        HashSet<string> priorBackedUpOriginals, HashSet<string> priorCreatedByOptiScaler)
    {
        var existedBefore = File.Exists(destPath);
        bool isOriginal = priorBackedUpOriginals.Contains(relativePath);
        bool isOptiCreated = priorCreatedByOptiScaler.Contains(relativePath);
        string? preHash = null;
        if (existedBefore && !isOriginal && !isOptiCreated)
        {
            preHash = InstallationFileOps.ComputeSha256(destPath);
            backups.BackupFile(storeKey, gameDir, relativePath);
            manifest.BackedUpFiles.Add(relativePath);
            AppServices.Diagnostics.Log($"[Install] Backed up existing file: {relativePath}");
        }

        rollbackJournal.CaptureFile(relativePath);
        File.Copy(sourcePath, destPath, true);
        manifest.InstalledFiles.Add(relativePath);
        InstallationManifestHelper.TrackManifestFileMutation(
            manifest,
            relativePath: relativePath,
            existedBefore: existedBefore && !isOptiCreated,
            preInstallHash: (!isOriginal && !isOptiCreated) ? preHash : null,
            postInstallHash: InstallationFileOps.ComputeSha256(destPath));
    }

    /// <summary>Backup-aware copy used by SwapFsr4Dll and InjectExtrasDll: a pre-existing game DLL
    /// is backed up and restorable; a file that didn't exist before is tracked as created.</summary>
    public static void CopyWithBackupTracking(IBackupRestoreCoordinator backups, InstallationManifest manifest,
        string storeKey, string gameDir, string destPath, string sourceContentPath)
    {
        var fileName = Path.GetFileName(destPath);
        var relativePath = Path.GetRelativePath(gameDir, destPath);
        if (!InstallationManifestHelper.IsSafeRelativePath(relativePath))
            throw new ArgumentException("The DLL swap target must be inside the game directory.", nameof(destPath));

        // A file already tracked as overwritten has a known original backed up — never re-backup.
        // A file tracked as created is ours from an earlier call, so it stays classified as created
        // even though File.Exists(destPath) is now true.
        bool trackedAsOverwritten = manifest.FilesOverwritten.Any(f => f.RelativePath.Equals(relativePath, StringComparison.OrdinalIgnoreCase))
                                    || manifest.BackedUpFiles.Contains(relativePath, StringComparer.OrdinalIgnoreCase);
        bool trackedAsCreated = manifest.FilesCreated.Any(f => f.RelativePath.Equals(relativePath, StringComparison.OrdinalIgnoreCase));
        bool isOriginalFile = trackedAsOverwritten || (!trackedAsCreated && File.Exists(destPath));

        string? preHash = null;
        if (isOriginalFile && !trackedAsOverwritten)
        {
            preHash = InstallationFileOps.ComputeSha256(destPath);
            if (!backups.BackupFile(storeKey, gameDir, relativePath))
                throw new Exception($"Could not back up '{fileName}' before installing.");
        }

        try
        {
            File.Copy(sourceContentPath, destPath, overwrite: true);
        }
        catch (Exception ex)
        {
            if (isOriginalFile && !trackedAsOverwritten)
                backups.RestoreFile(storeKey, gameDir, relativePath);
            throw new Exception($"Failed to write '{fileName}': {ex.Message}", ex);
        }

        InstallationManifestHelper.TrackManifestFileMutation(manifest, relativePath, existedBefore: isOriginalFile, preHash, InstallationFileOps.ComputeSha256(destPath));
    }

    /// <summary>Copies a cache tree into the game folder, tracking each destination exactly once
    /// and recording created directories in the manifest (used by HelixSR too).</summary>
    public static void InstallTree(
        IBackupRestoreCoordinator backups, InstallationManifest manifest, string storeKey, string gameDir,
        ITransactionJournal journal, IEnumerable<KeyValuePair<string, string>> destinations,
        HashSet<string> priorBackedUpOriginals, HashSet<string> priorCreatedByOptiScaler)
    {
        foreach (var (destRel, source) in destinations)
        {
            var destPath = Path.Combine(gameDir, destRel);
            var destDir = Path.GetDirectoryName(destPath);
            if (destDir != null && !Directory.Exists(destDir))
            {
                journal.CaptureDirectoryChain(destDir);
                Directory.CreateDirectory(destDir);
                var relDir = Path.GetRelativePath(gameDir, destDir);
                if (!manifest.InstalledDirectories.Contains(relDir))
                    manifest.InstalledDirectories.Add(relDir);
            }

            InstallFileWithBackupTracking(backups, manifest, storeKey, gameDir, source, destPath, destRel,
                journal, priorBackedUpOriginals, priorCreatedByOptiScaler);
        }
    }
}
