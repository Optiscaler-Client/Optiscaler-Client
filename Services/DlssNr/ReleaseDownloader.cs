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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using OptiscalerClient.Helpers;
using static OptiscalerClient.Helpers.HttpRetryHelper;

namespace OptiscalerClient.Services.DlssNr;

/// <summary>
/// Download → checksum → cache workflow shared by the DLSS-NR family. Concurrent callers for the
/// same version share one task, a rejected file is never moved into the cache, and the only
/// per-service decisions (sidecar lookup, extraction, cache file name) live in the policy.
/// </summary>
public sealed class ReleaseDownloader : IReleaseDownloader
{
    private readonly IReleaseCatalog _catalog;
    private readonly IReleaseAssetPolicy _policy;
    private readonly Func<HttpClient> _httpClient;
    private readonly IDiagnosticSink _log;
    private readonly string _cacheDir;
    private readonly ConcurrentDictionary<string, Task<string>> _inFlight = new(StringComparer.OrdinalIgnoreCase);

    public ReleaseDownloader(
        IReleaseCatalog catalog,
        IReleaseAssetPolicy policy,
        Func<HttpClient> httpClient,
        IDiagnosticSink log,
        string cacheDir)
    {
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _log = log ?? NullDiagnosticSink.Instance;
        _cacheDir = cacheDir;
    }

    public string CacheRootPath => _cacheDir;

    public string GetCachePath(string version)
    {
        var segment = SanitizeVersionName(version);
        var rootFull = PathContainment.GetFullRoot(_cacheDir);
        var resolved = Path.GetFullPath(Path.Combine(rootFull, segment));
        if (!PathContainment.IsUnderRoot(rootFull, resolved, allowRoot: false))
            throw new ArgumentException("Version resolves outside the cache directory.", nameof(version));
        return resolved;
    }

    public string GetCachedAssetPath(string version) => Path.Combine(GetCachePath(version), _policy.CacheFileName);

    public bool IsCached(string version) => File.Exists(GetCachedAssetPath(version));

    public bool IsDownloading(string version) => _inFlight.ContainsKey(version);

    public void DeleteCache(string version)
    {
        var dir = GetCachePath(version);
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }

    public List<string> GetDownloadedVersions()
    {
        if (!Directory.Exists(_cacheDir)) return new List<string>();
        return Directory.GetDirectories(_cacheDir)
            .Where(d => File.Exists(Path.Combine(d, _policy.CacheFileName)))
            .Select(Path.GetFileName)
            .Where(n => n != null)
            .Select(n => n!)
            .ToList();
    }

    public Task<string> DownloadAsync(string version, IProgress<double>? progress = null)
    {
        if (IsCached(version)) return Task.FromResult(GetCachedAssetPath(version));
        return _inFlight.GetOrAdd(version, v => DownloadCoreAsync(v, progress));
    }

    private async Task<string> DownloadCoreAsync(string version, IProgress<double>? progress)
    {
        try
        {
            return await DownloadCoreInnerAsync(version, progress);
        }
        finally
        {
            _inFlight.TryRemove(version, out _);
        }
    }

    private async Task<string> DownloadCoreInnerAsync(string version, IProgress<double>? progress)
    {
        var releases = await _catalog.GetReleasesAsync();
        var release = releases.FirstOrDefault(r => string.Equals(r.Version, version, StringComparison.OrdinalIgnoreCase))
            ?? throw new VersionUnavailableException(version, _policy.MissingAssetMessage);

        var destDir = GetCachePath(version);
        Directory.CreateDirectory(destDir);
        var tempPath = _policy.TempLayout == ReleaseDownloadTempLayout.TemporaryZip
            ? Path.Combine(Path.GetTempPath(), $"{_policy.Label}_{Guid.NewGuid():N}.zip")
            : GetCachedAssetPath(version) + ".download";

        try
        {
            _log.Log($"[{_policy.Label}] Downloading {release.DownloadUrl}");
            await ComponentManagementService.StreamToFileAsync(_httpClient, release.DownloadUrl, tempPath, progress);

            var expectedSha256 = release.Sha256 ?? await _policy.ResolveChecksumAsync(
                release,
                (url, maxRetries, timeoutSeconds) => GetWithRetryNoRateLimitAsync(_httpClient, url, maxRetries, timeoutSeconds),
                _log);
            if (string.IsNullOrEmpty(expectedSha256))
            {
                _log.Log($"[{_policy.Label}] No published checksum for {release.AssetName} — rejecting unverified download.");
                throw new InvalidOperationException(
                    $"No published SHA-256 checksum is available for {release.AssetName}; refusing to cache an unverified download.");
            }
            VerifyChecksum(tempPath, expectedSha256, release.AssetName);
            _log.Log($"[{_policy.Label}] SHA256 verified for {release.AssetName}");

            return await _policy.FinishDownloadAsync(tempPath, destDir, release);
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* best effort */ }
            _policy.CleanupFailedDownload(destDir);
            throw;
        }
        finally
        {
            if (_policy.TempLayout == ReleaseDownloadTempLayout.TemporaryZip)
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* best effort */ }
            }
        }
    }

    /// <summary>Verifies a staged download through the phase 0 integrity gate. A rejected file is
    /// never returned as cached; the caller deletes it as part of the failed-download cleanup.</summary>
    public static void VerifyChecksum(string path, string expectedSha256, string assetName)
    {
        var check = DownloadIntegrity.VerifyHash(path, expectedSha256);
        if (!check.IsValid)
        {
            var actual = check.Failure == IntegrityFailure.ReadError
                ? check.ErrorMessage
                : DownloadIntegrity.ComputeSha256(path);
            throw new InvalidOperationException(
                $"Downloaded file hash mismatch for {assetName} — expected {expectedSha256}, got {actual}. Discarded.");
        }
    }

    private static string SanitizeVersionName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("A version name is required.", nameof(name));
        if (name.Contains('/') || name.Contains('\\'))
            throw new ArgumentException("Version names cannot contain path separators.", nameof(name));

        var invalid = Path.GetInvalidFileNameChars();
        var sb = new System.Text.StringBuilder(name.Length);
        foreach (var c in name)
            sb.Append(invalid.Contains(c) ? '_' : c);

        var sanitized = sb.ToString().Trim();
        if (sanitized.Length == 0 || sanitized is "." or "..")
            throw new ArgumentException("Invalid version name.", nameof(name));
        return sanitized;
    }
}
