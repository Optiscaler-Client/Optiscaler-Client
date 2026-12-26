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
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services.Components;

/// <summary>
/// Per-runtime component state. These were static fields shared process-wide; they now live on an
/// instance obtained from <see cref="IRuntimeState.Caches"/> so isolated runtimes/tests do not share
/// version caches or download leases, while AppServices still hands out one shared instance.
/// </summary>
public sealed class ComponentState
{
    internal const string CacheKey = "components.state";

    internal static ComponentState Resolve(IRuntimeState? runtimeState = null) =>
        (runtimeState ?? AppServices.RuntimeState).Caches.GetOrCreate(CacheKey, () => new ComponentState());

    internal List<string>? _cachedOptiScalerVersions = null;
    internal HashSet<string> _cachedBetaVersions = new();
    internal HashSet<string> _cachedNightlyVersions = new();
    internal string? _cachedLatestBetaVersion = null;
    internal string? _cachedLatestNightlyVersion = null;
    internal string? _cachedLatestStableVersion = null;
    internal string? _cachedFakenvapiVersion = null;
    internal string? _cachedNukemFGVersion = null;
    internal DateTime _lastApiCheckTime = DateTime.MinValue;
    internal readonly SemaphoreSlim _checkSemaphore = new(1, 1);

    internal OptiScalerReleasesCache _releasesCache = new();
    internal ExtrasReleasesCache _extrasCache = new();
    internal List<string>? _cachedExtrasVersions = null;
    internal string? _cachedLatestExtrasVersion = null;

    internal OptiPatcherReleasesCache _optiPatcherCache = new();
    internal List<string>? _cachedOptiPatcherVersions = null;
    internal string? _cachedLatestOptiPatcherVersion = null;

    internal XeFGUnlockReleasesCache _xeFGUnlockCache = new();
    internal string? _cachedLatestXeFGUnlockVersion = null;

    internal FakenvapiReleasesCache _fakenvapiCache = new();
    internal List<string>? _cachedFakenvapiVersions = null;
    internal string? _cachedLatestFakenvapiVersion = null;

    internal HelixSRReleasesCache _helixSRCache = new();
    internal List<string>? _cachedHelixSRVersions = null;
    internal string? _cachedLatestHelixSRVersion = null;

    internal DlssEnablerMirrorReleasesCache _dlssEnablerMirrorCache = new();
    internal List<string>? _cachedDlssEnablerMirrorVersions = null;
    internal string? _cachedLatestDlssEnablerMirrorVersion = null;

    internal StreamlineReleasesCache _streamlineReleasesCache = new();
    internal List<string>? _cachedStreamlineVersions = null;
    internal string? _cachedLatestStreamlineVersion = null;

    internal RenodxCache _renodxCache = new();

    internal readonly object _downloadLock = new();
    internal readonly HashSet<string> _activeOptiDownloads = new(StringComparer.OrdinalIgnoreCase);

    internal const string SdkInt8Suffix = Fsr4VariantHelper.SdkInt8Suffix;
    internal static readonly Version FirstSdkInt8Upscaler = new(4, 1, 2);
}
