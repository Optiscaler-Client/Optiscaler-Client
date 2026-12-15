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
/// Process-wide component state. These were private static fields on ComponentManagementService;
/// keeping them in one shared holder preserves the original cross-window behaviour while the
/// facade and its collaborators each get access through <c>using static</c>.
/// </summary>
internal static class ComponentState
{
    internal static List<string>? _cachedOptiScalerVersions = null;
    internal static HashSet<string> _cachedBetaVersions = new();
    internal static HashSet<string> _cachedNightlyVersions = new();
    internal static string? _cachedLatestBetaVersion = null;
    internal static string? _cachedLatestNightlyVersion = null;
    internal static string? _cachedLatestStableVersion = null;
    internal static string? _cachedFakenvapiVersion = null;
    internal static string? _cachedNukemFGVersion = null;
    internal static DateTime _lastApiCheckTime = DateTime.MinValue;
    internal static readonly SemaphoreSlim _checkSemaphore = new(1, 1);

    internal static OptiScalerReleasesCache _releasesCache = new();
    internal static ExtrasReleasesCache _extrasCache = new();
    internal static List<string>? _cachedExtrasVersions = null;
    internal static string? _cachedLatestExtrasVersion = null;

    internal static OptiPatcherReleasesCache _optiPatcherCache = new();
    internal static List<string>? _cachedOptiPatcherVersions = null;
    internal static string? _cachedLatestOptiPatcherVersion = null;

    internal static XeFGUnlockReleasesCache _xeFGUnlockCache = new();
    internal static string? _cachedLatestXeFGUnlockVersion = null;

    internal static FakenvapiReleasesCache _fakenvapiCache = new();
    internal static List<string>? _cachedFakenvapiVersions = null;
    internal static string? _cachedLatestFakenvapiVersion = null;

    internal static HelixSRReleasesCache _helixSRCache = new();
    internal static List<string>? _cachedHelixSRVersions = null;
    internal static string? _cachedLatestHelixSRVersion = null;

    internal static DlssEnablerMirrorReleasesCache _dlssEnablerMirrorCache = new();
    internal static List<string>? _cachedDlssEnablerMirrorVersions = null;
    internal static string? _cachedLatestDlssEnablerMirrorVersion = null;

    internal static StreamlineReleasesCache _streamlineReleasesCache = new();
    internal static List<string>? _cachedStreamlineVersions = null;
    internal static string? _cachedLatestStreamlineVersion = null;

    internal static RenodxCache _renodxCache = new();

    internal static readonly object _downloadLock = new();
    internal static readonly HashSet<string> _activeOptiDownloads = new(StringComparer.OrdinalIgnoreCase);

    internal const string SdkInt8Suffix = Fsr4VariantHelper.SdkInt8Suffix;
    internal static readonly Version FirstSdkInt8Upscaler = new(4, 1, 2);
}
