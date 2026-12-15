// Optiscaler Client - A frontend for managing OptiScaler installations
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
using System.Threading;
using System.Threading.Tasks;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services.Installation;

/// <summary>Pre-install cleanup: fully undo a previous install (inside the new transaction),
/// snapshot the files that matter, then sweep residues from older dirty installs.</summary>
public interface IResidualArtifactCleaner
{
    Task PrepareAsync(InstallationContext context, CancellationToken cancellationToken);
    void CleanupPriorInstallForUpdate(string gameDir, string storeKey, InstallationManifest priorManifest, ITransactionJournal journal);
    List<KeyFileSnapshot> CapturePreInstallKeySnapshot(string gameDir, string injectionDllName);
    void RemovePluginsDirIfEmpty(string dir, ITransactionJournal? journal = null);
}

public sealed class ResidualArtifactCleaner : IResidualArtifactCleaner
{
    private readonly IDiagnosticSink _diagnostics = AppServices.Diagnostics;

    private readonly IBackupRestoreCoordinator _backups;
    private readonly IGameLayoutResolver _layout;

    public ResidualArtifactCleaner(
        IBackupRestoreCoordinator? backups = null,
        IGameLayoutResolver? layout = null,
        IDiagnosticSink? diagnostics = null)
    {
        _backups = backups ?? new BackupRestoreCoordinator(diagnostics: diagnostics);
        _layout = layout ?? new GameLayoutResolver(diagnostics);
        _diagnostics = diagnostics ?? AppServices.Diagnostics;
    }

    public async Task PrepareAsync(InstallationContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // ── Update mode: fully clean up the previous install first ──────────────
        // Equivalent to Uninstall, switch channel, Install — but inside this same rollback
        // transaction, so a later failure restores the previous, working install. Runs before
        // the key snapshot (which must reflect the state this fresh copy starts from) and before
        // residue cleanup (which only applies to the no-prior-manifest case).
        if (context.PriorManifest != null)
            CleanupPriorInstallForUpdate(context.GameDir, context.StoreKey, context.PriorManifest, context.Journal);

        context.Manifest.PreInstallKeyFiles = CapturePreInstallKeySnapshot(context.GameDir, context.Plan.InjectionDllName);

        // ── Pre-install: detect and remove residues from previous dirty installs ──
        // Inside the transaction: if the install fails later, the journal puts them back.
        if (!context.HasValidBackup)
        {
            var componentService = AppServices.Components;
            var cacheDirsForResidue = new List<string>();
            if (!string.IsNullOrEmpty(context.Plan.OptiscalerVersion))
            {
                var p = componentService.GetOptiScalerCachePath(context.Plan.OptiscalerVersion);
                if (Directory.Exists(p)) cacheDirsForResidue.Add(p);
            }
            var fakeDir = componentService.GetFakenvapiCachePath();
            if (Directory.Exists(fakeDir)) cacheDirsForResidue.Add(fakeDir);
            var nukemDir = componentService.GetNukemFGCachePath();
            if (Directory.Exists(nukemDir)) cacheDirsForResidue.Add(nukemDir);

            // Without a manifest a root FidelityFX DLL may well be the game's own: Step 2 / 2.05
            // back it up and replace it instead.
            var residueCandidates = InstallationArtifactCatalog.KnownOptiscalerArtifacts
                .Where(a => !InstallationManifestHelper.IsGameOwnableFfxDll(a));
            var residues = _backups.FindResiduesInGameDir(context.GameDir, residueCandidates, cacheDirsForResidue);
            foreach (var residue in residues)
            {
                var residuePath = Path.Combine(context.GameDir, residue);
                try
                {
                    context.Journal.CaptureFile(residue);
                    File.Delete(residuePath);
                    _diagnostics.Log($"[Install] Deleted residue from previous install: {residue}");
                }
                catch (Exception ex)
                {
                    _diagnostics.Log($"[Install] Could not delete residue '{residue}': {ex.Message}");
                }
            }
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }

    /// <summary>
    /// Fully undoes a previous OptiScaler install before this update's own files are copied in —
    /// deletes what it created, restores what it overwrote, and sweeps the same known
    /// artifacts/directories UninstallOptiScaler does. Every mutation goes through the journal;
    /// manifest/game-state bookkeeping stays with the new install.
    /// </summary>
    public void CleanupPriorInstallForUpdate(string gameDir, string storeKey, InstallationManifest priorManifest, ITransactionJournal rollbackJournal)
    {
        // Step 1: delete files the previous install created.
        var filesToDelete = priorManifest.FilesCreated.Count > 0
            ? priorManifest.FilesCreated.Select(f => f.RelativePath)
            : priorManifest.InstalledFiles;
        foreach (var relativePath in InstallationManifestHelper.GetSafeRelativePaths(filesToDelete)
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var filePath = Path.Combine(gameDir, relativePath);
                if (File.Exists(filePath))
                {
                    rollbackJournal.CaptureFile(relativePath);
                    File.Delete(filePath);
                    _diagnostics.Log($"[Install] Update cleanup: removed prior-install file '{relativePath}'");
                }
            }
            catch (Exception ex) { _diagnostics.Log($"[Install] Update cleanup: failed to remove prior file '{relativePath}': {ex.Message}"); }
        }

        // Step 1b: unconditionally sweep known OptiScaler files even if untracked in the manifest.
        foreach (var artifact in InstallationArtifactCatalog.KnownOptiscalerArtifacts)
        {
            if (InstallationManifestHelper.IsGameOwnableFfxDll(artifact) &&
                !GameLayoutResolver.IsProvablyOurFfxCopy(priorManifest, gameDir, artifact))
                continue;

            try
            {
                var artifactPath = Path.Combine(gameDir, artifact);
                if (File.Exists(artifactPath))
                {
                    rollbackJournal.CaptureFile(artifact);
                    File.Delete(artifactPath);
                    _diagnostics.Log($"[Install] Update cleanup: removed known artifact '{artifact}'");
                }
            }
            catch (Exception ex) { _diagnostics.Log($"[Install] Update cleanup: failed to remove known artifact '{artifact}': {ex.Message}"); }
        }

        // Step 2: restore files the previous install overwrote.
        IEnumerable<(string RelativePath, string? BackupRelativePath)> overwritten = priorManifest.FilesOverwritten.Count > 0
            ? priorManifest.FilesOverwritten.Select(r => (r.RelativePath, r.BackupRelativePath))
            : priorManifest.BackedUpFiles.Select(f => (f, (string?)null));
        foreach (var (relativePath, backupRelativePath) in overwritten)
        {
            try
            {
                rollbackJournal.CaptureFile(relativePath);
                if (_backups.RestoreFile(storeKey, gameDir, relativePath, backupRelativePath))
                    _diagnostics.Log($"[Install] Update cleanup: restored original '{relativePath}'");
            }
            catch (Exception ex) { _diagnostics.Log($"[Install] Update cleanup: failed to restore '{relativePath}': {ex.Message}"); }
        }

        // Step 3: remove now-empty installed subdirectories, deepest first.
        foreach (var installedDir in InstallationManifestHelper.GetSafeRelativePaths(priorManifest.InstalledDirectories)
                     .OrderByDescending(d => d.Length))
        {
            try
            {
                var dirPath = Path.Combine(gameDir, installedDir);
                if (Directory.Exists(dirPath) && !Directory.EnumerateFileSystemEntries(dirPath).Any())
                {
                    rollbackJournal.CaptureDirectoryChain(dirPath);
                    Directory.Delete(dirPath, recursive: false);
                }
            }
            catch (Exception ex) { _diagnostics.Log($"[Install] Update cleanup: failed to remove directory '{installedDir}': {ex.Message}"); }
        }

        // Step 3b: unconditionally sweep known OptiScaler directories. Capture every file inside
        // individually before the recursive delete — CaptureDirectoryChain only remembers the
        // shell, so a later failure in this install could not bring the contents back.
        foreach (var knownDir in InstallationArtifactCatalog.KnownOptiscalerDirectories)
        {
            foreach (var dirPath in GameLayoutResolver.ResolveKnownDirectoriesIgnoreCase(gameDir, knownDir).ToList())
            {
                try
                {
                    if (!InstallationFileOps.IsLink(dirPath))
                        foreach (var filePath in Directory.GetFiles(dirPath, "*", SearchOption.AllDirectories))
                            rollbackJournal.CaptureFile(Path.GetRelativePath(gameDir, filePath));
                    InstallationFileOps.DeleteDirectoryWithRetry(dirPath, true);
                    _diagnostics.Log($"[Install] Update cleanup: removed known directory '{Path.GetFileName(dirPath)}'");
                }
                catch (Exception ex) { _diagnostics.Log($"[Install] Update cleanup: failed to remove known directory '{knownDir}': {ex.Message}"); }
            }
        }

        RemovePluginsDirIfEmpty(gameDir, rollbackJournal);
    }

    /// <summary>Removes gameDir\plugins only when nothing is left in it once our own .asi files
    /// are gone. Anything else belongs to other mods (e.g. Cyberpunk's CET) and keeps the folder.</summary>
    public void RemovePluginsDirIfEmpty(string dir, ITransactionJournal? rollbackJournal = null)
    {
        foreach (var pluginsDir in GameLayoutResolver.ResolveKnownDirectoriesIgnoreCase(dir, "plugins").ToList())
        {
            try
            {
                if (InstallationFileOps.IsLink(pluginsDir) || !InstallationManifestHelper.ShouldRemovePluginsDirectory(
                        Directory.EnumerateFileSystemEntries(pluginsDir), InstallationArtifactCatalog.KnownPluginAsiFileNames))
                    continue;
                rollbackJournal?.CaptureDirectoryChain(pluginsDir);
                Directory.Delete(pluginsDir, recursive: false);
                _diagnostics.Log($"[Uninstall] Removed empty plugins directory: {pluginsDir}");
            }
            catch (Exception ex) { _diagnostics.Log($"[Uninstall] Could not remove plugins directory '{pluginsDir}': {ex.Message}"); }
        }
    }

    public List<KeyFileSnapshot> CapturePreInstallKeySnapshot(string gameDir, string injectionDllName)
    {
        var keys = new HashSet<string>(InstallationArtifactCatalog.CriticalFiles, StringComparer.OrdinalIgnoreCase)
        {
            injectionDllName,
            "OptiScaler.ini",
            "nvapi64.dll",
            "fakenvapi.dll",
            "dlssg_to_fsr3_amd_is_better.dll",
            Fsr4Int8DllHelper.LegacyFileName,
            Fsr4Int8DllHelper.CurrentFileName,
            Fsr4Int8DllHelper.RadianceCacheFileName,
            Fsr4Int8DllHelper.LoaderFileName,
            Fsr4Int8DllHelper.FrameGenerationFileName,
            Fsr4Int8DllHelper.DenoiserFileName
        };

        var snapshots = new List<KeyFileSnapshot>();
        foreach (var relPath in keys)
        {
            var fullPath = Path.Combine(gameDir, relPath);
            var existed = File.Exists(fullPath);
            snapshots.Add(new KeyFileSnapshot
            {
                RelativePath = relPath,
                Existed = existed,
                Sha256 = existed ? InstallationFileOps.ComputeSha256(fullPath) : null
            });
        }

        return snapshots.OrderBy(x => x.RelativePath, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
