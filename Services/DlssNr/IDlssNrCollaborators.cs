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
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services.DlssNr;

/// <summary>
/// Shared release listing for the whole DLSS-NR family. The three services differ only in which
/// GitHub asset counts as usable; that decision lives in <see cref="IReleaseAssetPolicy"/>.
/// </summary>
public interface IReleaseCatalog
{
    Task<List<DlssNrOnAmdRelease>> GetReleasesAsync(bool forceRefresh = false);
}

/// <summary>Download/cache/integrity workflow shared by every DLSS-NR release asset.</summary>
public interface IReleaseDownloader
{
    string CacheRootPath { get; }
    string GetCachePath(string version);
    string GetCachedAssetPath(string version);
    bool IsCached(string version);
    bool IsDownloading(string version);
    void DeleteCache(string version);
    List<string> GetDownloadedVersions();
    Task<string> DownloadAsync(string version, IProgress<double>? progress = null);
}

/// <summary>
/// One install attempt's before/after bookkeeping. The snapshot, backup, manifest and restore
/// rules are identical for every DLSS-NR mod that writes files into a game folder.
/// </summary>
public interface IModInstallSession
{
    string GameDir { get; }
    string ManifestStoreKey { get; }
    IReadOnlyDictionary<string, (long Size, DateTime WriteUtc)> BeforeSnapshot { get; }

    bool IsMarkerFromThisSession(string markerFileName);
    InstallationManifest BuildManifest();
    void SaveManifest();
}

/// <summary>Runs an external mod installer without showing a window of our own.</summary>
public interface IExternalInstallerRunner
{
    Task<ExternalInstallerResult> RunAutomatedInstallAsync(
        string stagedExe, string gameDir, string markerPath, bool isModeB,
        string? expectedExeFileName, Func<Task<bool>> tryFinishInstall);

    Task<bool> RunGuiInstallAsync(
        string stagedExe, string gameDir, string markerPath, bool canLaunchDirectly,
        Func<Task<bool>> tryFinishInstall);
}

public enum ExternalInstallerResult
{
    Success,
    Failed,
    RequiresElevation
}

/// <summary>Machine-wide cache of the already-converted Mode B output.</summary>
public interface IModeBOutputCache
{
    string CacheDirPath { get; }
    string WeightsPath { get; }

    bool IsCached();
    long GetSize();
    void Delete();
    void CacheFrom(IModInstallSession session, string version);
    bool TryApply(Game game, string gameDir, string danielVersion, string manifestStoreKey);
}

/// <summary>
/// UI requests made by the services. The View layer owns the Avalonia implementation; services
/// only know these calls, so they no longer construct windows or call ShowDialog themselves.
/// </summary>
public interface IDialogService
{
    Task<bool> ShowNvngxPickerAsync(object? owner, Game game, string danielVersion, bool isModeB);

    Task<DefenderExclusionDialogResult> ShowDefenderExclusionOfferAsync(
        object? owner, string title, string message, string confirmText, string thirdButtonText);
}

public enum DefenderExclusionChoice
{
    Cancel,
    Confirm,
    ThirdButton
}

public readonly record struct DefenderExclusionDialogResult(bool Confirmed, DefenderExclusionChoice Choice);

/// <summary>Localized strings, without requiring the service to reach into Application.Current.</summary>
public interface ILocalizationService
{
    string GetString(string key, string fallback);
}

/// <summary>OS facts used by install flows, so the services don't query OperatingSystem directly.</summary>
public interface IPlatformGuard
{
    bool IsWindows { get; }
    bool IsLinux { get; }
}

public enum ReleaseChecksumSource
{
    None,
    SumsFile,
    Sidecar,
    ReleaseBody
}

public enum ReleaseDownloadTempLayout
{
    SiblingTemp,
    TemporaryZip
}

/// <summary>
/// The small, per-service policy seam: repository, asset selection, checksum source and what to
/// do with a verified download. Shared catalog/downloader code never knows which mod it serves.
/// </summary>
public interface IReleaseAssetPolicy
{
    string Owner { get; }
    string Repo { get; }
    string Label { get; }
    string CacheFileName { get; }
    string MissingAssetMessage { get; }
    TimeSpan CacheTtl { get; }
    bool PreferCacheOnEmptyResponse { get; }
    ReleaseChecksumSource ChecksumSource { get; }
    ReleaseDownloadTempLayout TempLayout { get; }

    bool TrySelectRelease(JsonElement releaseElement, out DlssNrOnAmdRelease? release);

    Task<string?> ResolveChecksumAsync(
        DlssNrOnAmdRelease release,
        Func<string, int, int, Task<HttpResponseMessage>> getAsync,
        IDiagnosticSink log);

    /// <summary>Moves/extracts a verified download into the cache and returns the cached asset path.</summary>
    Task<string> FinishDownloadAsync(string downloadedPath, string destDir, DlssNrOnAmdRelease release);

    /// <summary>Best-effort cleanup of partially staged cache output after a failed download.</summary>
    void CleanupFailedDownload(string destDir);
}
