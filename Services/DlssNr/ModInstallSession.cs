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

namespace OptiscalerClient.Services.DlssNr;

/// <summary>
/// The DLSS-NR install-session collaborator. Snapshot → pre-emptive DLL backup → manifest diff
/// → restore is the same for danielblnc's Windows installer and the other family members; keeping
/// it here preserves the phase 0 rule that a backup is deleted only after a successful restore.
/// </summary>
public class ModInstallSession : IModInstallSession
{
    private readonly BackupStoreService _backupStore;
    private readonly IDiagnosticSink _log;
    private readonly string _stagedExeFileName;
    private readonly string _nvngxFileName;
    private readonly string _label;

    public string GameDir { get; }
    public string ManifestStoreKey { get; }
    public IReadOnlyDictionary<string, (long Size, DateTime WriteUtc)> BeforeSnapshot { get; }

    public ModInstallSession(
        string gameDir,
        string manifestStoreKey,
        IReadOnlyDictionary<string, (long Size, DateTime WriteUtc)> beforeSnapshot,
        string stagedExeFileName,
        string nvngxFileName,
        BackupStoreService backupStore,
        IDiagnosticSink log,
        string label = "SetupNr")
    {
        GameDir = gameDir;
        ManifestStoreKey = manifestStoreKey;
        BeforeSnapshot = beforeSnapshot;
        _stagedExeFileName = stagedExeFileName;
        _nvngxFileName = nvngxFileName;
        _backupStore = backupStore;
        _log = log ?? NullDiagnosticSink.Instance;
        _label = label;
    }

    /// <summary>Snapshots the game folder and backs up every pre-existing top-level DLL (so a proxy
    /// DLL choice that happens to collide with one of the game's own is restorable later).</summary>
    public static ModInstallSession Create(
        string gameDir,
        string manifestStoreKey,
        string stagedExeFileName,
        string nvngxFileName,
        BackupStoreService backupStore,
        IDiagnosticSink log,
        string label = "SetupNr")
    {
        var before = SnapshotTopLevel(gameDir, log, label);
        foreach (var name in before.Keys)
        {
            if (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(name, nvngxFileName, StringComparison.OrdinalIgnoreCase))
                backupStore.BackupFile(manifestStoreKey, gameDir, name);
        }
        return new ModInstallSession(gameDir, manifestStoreKey, before, stagedExeFileName,
            nvngxFileName, backupStore, log, label);
    }

    /// <summary>True when the marker is new, or was rewritten, since the session's baseline snapshot
    /// was taken — i.e. the installer actually produced it during this run rather than it being a
    /// leftover from a previous one.</summary>
    public bool IsMarkerFromThisSession(string markerFileName)
    {
        var markerPath = Path.Combine(GameDir, markerFileName);
        if (!BeforeSnapshot.TryGetValue(markerFileName, out var before))
            return true; // wasn't there when we started — it is ours

        try
        {
            var info = new FileInfo(markerPath);
            return info.Length != before.Size || info.LastWriteTimeUtc != before.WriteUtc;
        }
        catch (Exception ex)
        {
            // Can't tell — treat it as stale rather than reporting a phantom success.
            _log.Log($"[{_label}] Could not stat '{markerPath}': {ex.Message}");
            return false;
        }
    }

    /// <summary>Diffs the game folder against the baseline and builds the manifest recording what
    /// changed — new files as FilesCreated, backed-up changed DLLs as FilesOverwritten.</summary>
    public InstallationManifest BuildManifest()
    {
        var after = SnapshotTopLevel(GameDir, _log, _label);
        var manifest = new InstallationManifest
        {
            OperationStatus = "committed",
            StartedAtUtc = DateTime.UtcNow.ToString("O"),
            FinishedAtUtc = DateTime.UtcNow.ToString("O"),
            IncludesOptiscaler = false,
            InstalledGameDirectory = GameDir,
        };

        var created = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { _stagedExeFileName };
        if (File.Exists(Path.Combine(GameDir, _nvngxFileName))) created.Add(_nvngxFileName);

        foreach (var (name, info) in after)
        {
            if (!BeforeSnapshot.TryGetValue(name, out var before))
            {
                created.Add(name);
            }
            else if (before.Size != info.Size || before.WriteUtc != info.WriteUtc)
            {
                if (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(name, _nvngxFileName, StringComparison.OrdinalIgnoreCase))
                {
                    manifest.FilesOverwritten.Add(new ManifestFileRecord
                    {
                        RelativePath = name,
                        BackupRelativePath = name,
                        ExistedBefore = true,
                    });
                }
                else
                {
                    _log.Log($"[{_label}] '{name}' changed during install but wasn't backed up (not a top-level .dll) — won't be restorable on uninstall.");
                }
            }
        }

        foreach (var name in created)
            manifest.FilesCreated.Add(new ManifestFileRecord { RelativePath = name, ExistedBefore = false });

        return manifest;
    }

    public void SaveManifest() => _backupStore.SaveManifest(ManifestStoreKey, BuildManifest());

    /// <summary>Uninstall counterpart: deletes only the files this manifest created, restores every
    /// overwritten original, sweeps runtime-only artifacts and — crucially — keeps the backup store
    /// whenever any restore failed.</summary>
    public static DlssNrRestoreOutcome RestoreFromManifest(
        string gameDir,
        string storeKey,
        BackupStoreService backupStore,
        IDiagnosticSink log,
        IReadOnlyList<string> runtimeFileNames,
        string runtimePassFileGlob,
        string runtimeDumpFileGlob,
        string label = "DlssNrOnAmd")
    {
        var manifest = backupStore.LoadManifest(storeKey);
        if (manifest == null)
        {
            // No manifest means an install that never completed its bookkeeping — which is
            // exactly the case that leaves the game folder full of the mod's files with nothing
            // tracking them. Still sweep what is unambiguously the mod's.
            log.Log($"[{label}] No manifest for '{gameDir}' — sweeping runtime artifacts only.");
            SweepRuntimeArtifacts(gameDir, runtimeFileNames, runtimePassFileGlob, runtimeDumpFileGlob, log, label);
            return new DlssNrRestoreOutcome(Array.Empty<string>());
        }

        log.Log($"[{label}] Uninstalling from manifest: created=[{string.Join(", ", manifest.FilesCreated.Select(f => f.RelativePath))}], overwritten=[{string.Join(", ", manifest.FilesOverwritten.Select(f => f.RelativePath))}]");

        // OptiScaler's own manifest for this same game folder (plain gameDir key, no "::dlssnr"
        // suffix) — checked before deleting any file so "Mode B" never rips out a proxy DLL
        // OptiScaler currently depends on, even if this manifest's split ever got it wrong.
        var optiManifest = backupStore.LoadManifest(gameDir);

        var failedRestores = new List<string>();
        foreach (var f in manifest.FilesCreated)
        {
            if (optiManifest != null && optiManifest.InstalledFiles.Contains(f.RelativePath, StringComparer.OrdinalIgnoreCase))
            {
                log.Log($"[{label}] Skipping delete of '{f.RelativePath}' — OptiScaler's own manifest claims it.");
                continue;
            }
            var path = Path.Combine(gameDir, f.RelativePath);
            try { if (File.Exists(path)) File.Delete(path); }
            catch (Exception ex)
            {
                failedRestores.Add(f.RelativePath);
                log.Log($"[{label}] Could not delete '{path}': {ex.Message}");
            }
        }

        var overwrittenByPath = new Dictionary<string, ManifestFileRecord>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in manifest.FilesOverwritten)
            overwrittenByPath[f.RelativePath] = f;

        failedRestores.AddRange(RestoreSafety.RestoreAll(overwrittenByPath.Keys, relativePath =>
        {
            var f = overwrittenByPath[relativePath];
            try
            {
                if (backupStore.RestoreFile(storeKey, gameDir, relativePath, f.BackupRelativePath))
                    return true;

                log.Log($"[{label}] No backup to restore for '{relativePath}'.");
                return false;
            }
            catch (Exception ex)
            {
                log.Log($"[{label}] Could not restore '{relativePath}': {ex.Message}");
                throw;
            }
        }));

        // Not manifest-tracked — only ever this mod's, so always safe to sweep directly.
        SweepRuntimeArtifacts(gameDir, runtimeFileNames, runtimePassFileGlob, runtimeDumpFileGlob, log, label);

        if (RestoreSafety.CanDeleteBackup(failedRestores))
        {
            backupStore.DeleteBackup(storeKey);
        }
        else
        {
            // A locked/corrupt backup is the only copy of the original file: keep it, along
            // with the manifest, so the uninstall can be retried instead of losing the game DLL.
            log.Log($"[{label}] Backup store KEPT: {failedRestores.Count} path(s) could not be restored: {string.Join(", ", failedRestores)}");
        }

        return new DlssNrRestoreOutcome(failedRestores);
    }

    public static void SweepRuntimeArtifacts(
        string gameDir,
        IReadOnlyList<string> runtimeFileNames,
        string runtimePassFileGlob,
        string runtimeDumpFileGlob,
        IDiagnosticSink log,
        string label = "DlssNrOnAmd")
    {
        foreach (var name in runtimeFileNames)
        {
            try
            {
                var path = Path.Combine(gameDir, name);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex) { log.Log($"[{label}] Could not delete '{name}': {ex.Message}"); }
        }
        SweepGlob(gameDir, runtimePassFileGlob, log, label);
        SweepGlob(gameDir, runtimeDumpFileGlob, log, label);
    }

    private static void SweepGlob(string gameDir, string glob, IDiagnosticSink log, string label)
    {
        try
        {
            foreach (var file in Directory.GetFiles(gameDir, glob))
            {
                try { File.Delete(file); }
                catch (Exception ex) { log.Log($"[{label}] Could not delete '{file}': {ex.Message}"); }
            }
        }
        catch (Exception ex) { log.Log($"[{label}] Could not sweep '{glob}': {ex.Message}"); }
    }

    private static Dictionary<string, (long Size, DateTime WriteUtc)> SnapshotTopLevel(
        string gameDir, IDiagnosticSink log, string label)
    {
        var result = new Dictionary<string, (long Size, DateTime WriteUtc)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var file in Directory.GetFiles(gameDir))
            {
                var info = new FileInfo(file);
                result[info.Name] = (info.Length, info.LastWriteTimeUtc);
            }
        }
        catch (Exception ex)
        {
            log.Log($"[{label}] Could not snapshot '{gameDir}': {ex.Message}");
        }
        return result;
    }
}
