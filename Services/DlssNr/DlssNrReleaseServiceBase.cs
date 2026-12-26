// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Models;

namespace OptiscalerClient.Services.DlssNr;

/// <summary>Shared release catalog + download-cache stack for the DLSS-NR services.</summary>
public abstract class DlssNrReleaseServiceBase
{
    protected readonly IReleaseCatalog _releases;
    protected readonly IReleaseDownloader _downloads;

    protected DlssNrReleaseServiceBase(
        IReleaseAssetPolicy policy, IDiagnosticSink log, string cacheFolder, string releasesCacheFile)
    {
        var baseDir = AppPaths.GetAppDataRoot();
        var cacheDir = Path.Combine(baseDir, "Cache", cacheFolder);
        Func<HttpClient> httpClient = () => NetworkService.GetHttpClient();
        _releases = new ReleaseCatalog(policy, httpClient, log, Path.Combine(baseDir, releasesCacheFile));
        _downloads = new ReleaseDownloader(_releases, policy, httpClient, log, cacheDir);
    }

    public Task<List<DlssNrOnAmdRelease>> GetReleasesAsync(bool forceRefresh = false)
        => _releases.GetReleasesAsync(forceRefresh);

    public string CacheRootPath => _downloads.CacheRootPath;
    public string GetCachePath(string version) => _downloads.GetCachePath(version);
    public bool IsCached(string version) => _downloads.IsCached(version);
    public bool IsDownloading(string version) => _downloads.IsDownloading(version);
    public void DeleteCache(string version) => _downloads.DeleteCache(version);
    public List<string> GetDownloadedVersions() => _downloads.GetDownloadedVersions();
    public Task<string> DownloadAsync(string version, IProgress<double>? progress = null)
        => _downloads.DownloadAsync(version, progress);
}
