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
using OptiscalerClient.Models;

namespace OptiscalerClient.Services.Installation;

/// <summary>Validates a request and assembles the per-attempt state (resolved directory,
/// committed prior manifest, initial manifest, collaborators, default step order). All
/// pre-transaction checks stay here so their exception types/messages are unchanged.</summary>
public interface IInstallationPlanBuilder
{
    InstallationContext Build(InstallationPlan plan);
}

public sealed class InstallationPlanBuilder : IInstallationPlanBuilder
{
    private readonly IDiagnosticSink _diagnostics = AppServices.Diagnostics;

    private readonly IBackupRestoreCoordinator _backups;
    private readonly IGameLayoutResolver _layout;
    private readonly IInstallationIniEditor _ini;
    private readonly IResidualArtifactCleaner _cleaner;
    private readonly Func<string, ITransactionJournal> _journalFactory;

    public InstallationPlanBuilder(
        IBackupRestoreCoordinator? backups = null,
        IGameLayoutResolver? layout = null,
        IInstallationIniEditor? ini = null,
        IResidualArtifactCleaner? cleaner = null,
        Func<string, ITransactionJournal>? journalFactory = null,
        IDiagnosticSink? diagnostics = null)
    {
        _diagnostics = diagnostics ?? AppServices.Diagnostics;
        _backups = backups ?? new BackupRestoreCoordinator(diagnostics: _diagnostics);
        _layout = layout ?? new GameLayoutResolver(_diagnostics);
        _ini = ini ?? new InstallationIniEditor(diagnostics: _diagnostics);
        _cleaner = cleaner ?? new ResidualArtifactCleaner(_backups, _layout, _diagnostics);
        _journalFactory = journalFactory ?? (dir => new TransactionJournal(dir, _diagnostics));
    }

    public InstallationContext Build(InstallationPlan plan)
    {
        _diagnostics.Log($"[Install] Starting OptiScaler installation for game: {plan.Game.Name}");
        _diagnostics.Log($"[Install] Version: {plan.OptiscalerVersion}, Injection: {plan.InjectionDllName}");
        _diagnostics.Log($"[Install] Cache path: {plan.CachePath}");

        if (!Directory.Exists(plan.CachePath))
            throw new DirectoryNotFoundException("Updates cache directory not found. Please download OptiScaler first.");

        var cacheFiles = Directory.GetFiles(plan.CachePath, "*.*", SearchOption.AllDirectories);
        if (cacheFiles.Length == 0)
            throw new Exception("Cache directory is empty. Download update again.");

        _diagnostics.Log($"[Install] Cache contains {cacheFiles.Length} files");

        // Determine game directory intelligently (base exe, Phoenix override, or user modal).
        string? gameDir;
        if (plan.OverrideGameDir != null)
        {
            gameDir = plan.OverrideGameDir;
            _diagnostics.Log($"[Install] Using override game directory: {gameDir}");
        }
        else
        {
            gameDir = _layout.DetermineInstallDirectory(plan.Game);
            if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir))
                throw new Exception("Could not automatically detect the game directory. Please use Manual Install.");
            _diagnostics.Log($"[Install] Detected game directory: {gameDir}");
        }

        if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir))
            throw new Exception("Installation cancelled or valid directory not found.");

        // dlssg_for_sm86 has its own backup record: installing OptiScaler under one of its proxy
        // names would back the mod up as a game "original". Refuse instead of silently changing
        // the user's injection method.
        var dlssgProxyNames = DlssgSm86Records.GetInstalledProxyNames(plan.Game, gameDir);
        if (dlssgProxyNames.Contains(plan.InjectionDllName, StringComparer.OrdinalIgnoreCase))
            throw new DlssgSm86ProxyCollisionException(plan.InjectionDllName, dlssgProxyNames);

        // storeKey is always the stable game root (game.InstallPath), consistent after restarts.
        var storeKey = plan.StoreKey;
        var journal = _journalFactory(gameDir);
        plan.ShouldInstallFakenvapi = plan.InstallFakenvapi &&
            (!plan.EnsureFakenvapiIfMissing || !File.Exists(Path.Combine(gameDir, "fakenvapi.dll")));

        _diagnostics.Log($"[Install] External backup store: {_backups.GetBackupRoot(storeKey)}");

        // Capture the prior manifest BEFORE overwriting it: during an update, SaveManifest would
        // otherwise replace the committed record and Backups would overwrite the game's originals
        // with OptiScaler's own DLLs. Read once instead of HasValidBackup + LoadManifest.
        var priorManifest = _backups.LoadManifest(storeKey);
        bool hasValidBackup = priorManifest != null &&
            string.Equals(priorManifest.OperationStatus, "committed", StringComparison.OrdinalIgnoreCase);
        if (!hasValidBackup) priorManifest = null;

        // Deliberately empty (never populated from priorManifest): CleanupPriorInstallForUpdate
        // already restored/removed the previous install, so whatever is on disk now is either
        // genuinely original or nonexistent — exactly the fresh-install case these sets handle.
        // Populating them from a different channel's file set let stale files survive as residue.

        // ── Auto-preserve existing OptiScaler.ini settings across updates ─────────
        // Step 2 overwrites the ini unconditionally; if the caller didn't provide real overrides,
        // snapshot the current on-disk ini now so the profile layer can merge it back.
        var effectiveProfile = plan.Profile;
        if (priorManifest != null && (effectiveProfile == null || effectiveProfile.IniSettings.Count == 0))
        {
            var existingIniPath = _layout.ResolveOptiScalerIniPathInstance(gameDir);
            if (File.Exists(existingIniPath))
            {
                try
                {
                    var profileService = AppServices.Profiles;
                    var autoProfile = profileService.CreateProfileFromIni(existingIniPath, "__AutoPreservedOnUpdate");
                    if (autoProfile.IniSettings.Count > 0)
                    {
                        effectiveProfile = autoProfile;
                        _diagnostics.Log($"[Install] Auto-captured {autoProfile.IniSettings.Sum(s => s.Value.Count)} existing OptiScaler.ini setting(s) to preserve across update");
                    }
                }
                catch (Exception ex)
                {
                    _diagnostics.Log($"[Install] Could not auto-capture existing OptiScaler.ini before update: {ex.Message}");
                }
            }
        }

        var manifest = new InstallationManifest
        {
            OperationId = Guid.NewGuid().ToString("N"),
            OperationStatus = "in_progress",
            StartedAtUtc = DateTime.UtcNow.ToString("O"),
            InjectionMethod = plan.InjectionDllName,
            InstallDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            OptiscalerVersion = plan.OptiscalerVersion,
            IncludesOptiscaler = true,
            IncludesFakenvapi = plan.ShouldInstallFakenvapi,
            IncludesNukemFG = plan.InstallNukemFG,
            IncludesStreamline = plan.InstallStreamline,
            // Store the EXACT directory used (already resolved for Phoenix/UE5 games).
            InstalledGameDirectory = gameDir
        };

        manifest.ExpectedFinalMarkers.Add(plan.InjectionDllName);
        manifest.AppliedProfileName = plan.Profile?.Name;

        // Carry over directories installed by the prior run so uninstall removes them even
        // though they already existed when this install started.
        if (priorManifest != null)
        {
            foreach (var dir in priorManifest.InstalledDirectories)
                if (!manifest.InstalledDirectories.Contains(dir))
                    manifest.InstalledDirectories.Add(dir);
        }

        // Persist immediately as in-progress so crashes can be recovered later.
        _backups.SaveManifest(storeKey, manifest);

        var context = new InstallationContext
        {
            Plan = plan,
            GameDir = gameDir,
            CacheFiles = cacheFiles,
            Manifest = manifest,
            PriorManifest = priorManifest,
            HasValidBackup = hasValidBackup,
            EffectiveProfile = effectiveProfile,
            Journal = journal,
            Backups = _backups,
            Layout = _layout,
            Ini = _ini,
            Cleaner = _cleaner
        };

        if (plan.Steps.Count == 0)
            foreach (var step in InstallationSteps.CreateDefault())
                plan.Steps.Add(step);

        return context;
    }
}
