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
using System.Threading;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services.Installation;

/// <summary>
/// One install request. Replaces the 21-parameter facade signature so the orchestrator and the
/// individual <see cref="IComponentInstallStep"/>s can be tested without going through the View.
/// </summary>
public sealed class InstallationPlan
{
    public required Game Game { get; init; }
    public required string CachePath { get; init; }
    public string InjectionDllName { get; init; } = "dxgi.dll";

    public bool InstallFakenvapi { get; init; }
    public string FakenvapiCachePath { get; init; } = "";
    public bool InstallNukemFG { get; init; }
    public string NukemFGCachePath { get; init; } = "";
    public string? OptiscalerVersion { get; init; }
    public string? OverrideGameDir { get; init; }
    public OptiScalerProfile? Profile { get; init; }
    public bool IsRdna4 { get; init; }
    public bool IsRdna2 { get; init; }
    public bool InstallStreamline { get; init; }
    public string StreamlineCachePath { get; init; } = "";
    public bool EnsureFakenvapiIfMissing { get; init; }
    public bool InstallDlssEnabler { get; init; }
    public string DlssEnablerCachePath { get; init; } = "";
    public bool InstallRenodx { get; init; }
    public string RenodxAddonCachePath { get; init; } = "";
    public GpuInfo? Gpu { get; init; }
    public string DxgiSpoofing { get; init; } = "auto";
    public CancellationToken CancellationToken { get; init; }

    /// <summary>The ordered steps. The plan builder populates the production order; callers may
    /// insert or replace a step to exercise failure/cancellation paths in tests.</summary>
    public IList<IComponentInstallStep> Steps { get; } = new List<IComponentInstallStep>();

    public string StoreKey => Game.InstallPath;

    /// <summary>Computed by the builder once the game directory is known.</summary>
    public bool ShouldInstallFakenvapi { get; set; }
}

/// <summary>
/// Mutable state shared by the steps of one install attempt: the manifest being built, the
/// external backup store, and the transaction journal that can undo every filesystem mutation.
/// </summary>
public sealed class InstallationContext
{
    public required InstallationPlan Plan { get; init; }
    public required string GameDir { get; init; }
    public required string[] CacheFiles { get; init; }
    public required InstallationManifest Manifest { get; init; }
    public required ITransactionJournal Journal { get; init; }
    public required IBackupRestoreCoordinator Backups { get; init; }
    public required IGameLayoutResolver Layout { get; init; }
    public required IInstallationIniEditor Ini { get; init; }
    public required IResidualArtifactCleaner Cleaner { get; init; }

    public InstallationManifest? PriorManifest { get; set; }
    public bool HasValidBackup { get; set; }
    public OptiScalerProfile? EffectiveProfile { get; set; }
    public string? MainDllPath { get; set; }
    public bool PreservedReshadeAsReshade64 { get; set; }

    /// <summary>Deliberately empty: after the update cleanup nothing on disk is known to be ours.</summary>
    public HashSet<string> PriorBackedUpOriginals { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> PriorCreatedByOptiScaler { get; } = new(StringComparer.OrdinalIgnoreCase);

    public string StoreKey => Plan.StoreKey;
}
