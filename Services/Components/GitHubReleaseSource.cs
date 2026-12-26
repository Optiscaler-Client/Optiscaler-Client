// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using static OptiscalerClient.Helpers.HttpRetryHelper;

namespace OptiscalerClient.Services.Components;

/// <summary>
/// Every GitHub release read for component catalogs and per-version URL resolution. The HTTP
/// listing/parsing skeleton lives once in <see cref="FetchReleasesAsync{T}"/>; each component
/// only supplies its asset filter and entry mapping, so the catalog rules cannot drift apart.
/// </summary>
public sealed class GitHubReleaseSource : ComponentCollaborator, IGitHubReleaseSource
{
    private readonly IFsr4VariantPolicy _policy;

    public GitHubReleaseSource(ComponentSession session, ComponentServiceDependencies dependencies,
        IFsr4VariantPolicy? policy = null)
        : base(session, dependencies)
    {
        _policy = policy ?? new Fsr4VariantPolicy(session);
    }

    public Task<HttpResponseMessage> GetAsync(string url, int maxRetries = 3, int timeoutSeconds = 30)
        => GetWithRetryAsync(_getClient, url, maxRetries, timeoutSeconds);

    public async Task<(string? Url, string? Json)> ResolveReleaseAssetAsync(
        RepositoryConfig config, string version, IEnumerable<string> tagPrefixes,
        Func<JsonElement, string?> assetSelector, string label,
        int maxRetries = 2, int timeoutSeconds = 15)
    {
        string? downloadUrl = null;
        string? releaseJson = null;
        foreach (var prefix in tagPrefixes)
        {
            try
            {
                var apiUrl = $"https://api.github.com/repos/{config.RepoOwner}/{config.RepoName}/releases/tags/{prefix}{version}";
                using var response = await GetWithRetryAsync(_getClient, apiUrl,
                    maxRetries: maxRetries, timeoutSeconds: timeoutSeconds);
                if (!response.IsSuccessStatusCode) continue;

                releaseJson = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(releaseJson);
                downloadUrl = assetSelector(doc.RootElement);
                if (!string.IsNullOrEmpty(downloadUrl)) break;
            }
            catch (Exception ex)
            {
                Log($"[{label}] API lookup attempt failed: {ex.Message}");
            }
        }
        return (downloadUrl, releaseJson);
    }

    public Task<List<ExtrasReleaseEntry>> FetchExtrasReleasesAsync(
        RepositoryConfig config, string logTag, Fsr4DllVariant? forcedVariant)
        => FetchExtrasReleasesFromRepoAsync(config, logTag, forcedVariant);

    public async Task<string?> CheckComponentUpdateAsync(string componentName, RepositoryConfig config)
    {
        try
        {
            var url = $"https://api.github.com/repos/{config.RepoOwner}/{config.RepoName}/releases/latest";
            using var response = await GetWithRetryAsync(_getClient, url);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            var version = GitHubReleaseParser.ReadSingleReleaseVersion(json);
            if (version != null)
                Log($"[ComponentCheck] {componentName} Raw Tag: {version}");
            return version;
        }
        catch (Exception ex)
        {
            Log($"[ComponentCheck] {componentName} failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Shared listing loop: validate config, GET /releases, parse the JSON array, normalize each
    /// tag and pick a download URL with <paramref name="assetFilter"/>. Returning null from
    /// <paramref name="createEntry"/> skips that release. Errors are logged and swallowed unless
    /// <paramref name="rethrowOnError"/> is set.
    /// </summary>
    private async Task<List<T>> FetchReleasesAsync<T>(
        RepositoryConfig config,
        string logTag,
        Func<string, string, bool>? assetFilter,
        Func<JsonElement, string, string?, T?> createEntry,
        int perPage = 30,
        bool rethrowOnError = false)
    {
        var entries = new List<T>();
        var repoLabel = $"{config.RepoOwner}/{config.RepoName}";

        try
        {
            if (string.IsNullOrEmpty(config.RepoOwner) || string.IsNullOrEmpty(config.RepoName))
            {
                Log($"[{logTag}] Skipping {repoLabel}: empty config");
                return entries;
            }

            var url = $"https://api.github.com/repos/{config.RepoOwner}/{config.RepoName}/releases?per_page={perPage}";
            using var response = await GetWithRetryAsync(_getClient, url);
            Log($"[{logTag}] GET {url} → HTTP {(int)response.StatusCode}");
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                Log($"[{logTag}] ERROR: Expected JSON array, got {doc.RootElement.ValueKind}");
                return entries;
            }

            foreach (var element in doc.RootElement.EnumerateArray())
            {
                if (!GitHubReleaseParser.TryGetVersion(element, out var version)) continue;
                var downloadUrl = assetFilter == null
                    ? null
                    : GitHubReleaseParser.SelectAssetUrl(element, assetFilter);
                var entry = createEntry(element, version, downloadUrl);
                if (entry != null) entries.Add(entry);
            }

            Log($"[{logTag}] {repoLabel} → {entries.Count} release(s)");
        }
        catch (Exception ex)
        {
            Log($"[{logTag}] {repoLabel} → ERROR: {ex.Message}");
            if (rethrowOnError) throw;
        }

        return entries;
    }

    public async Task<List<OptiScalerReleaseEntry>> FetchAllReleasesWithUrlAsync(
        RepositoryConfig config, bool isBeta, bool isNightly = false)
    {
        bool latestStableMarked = false;
        bool latestBetaMarked = false;
        bool latestNightlyMarked = false;

        return await FetchReleasesAsync(
            config, "FetchVersions",
            (_, assetUrl) => assetUrl.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                             assetUrl.EndsWith(".7z", StringComparison.OrdinalIgnoreCase),
            (element, version, downloadUrl) =>
            {
                bool isPrerelease = GitHubReleaseParser.IsPrerelease(element);
                bool isLatestStable = false, isLatestBeta = false, isLatestNightly = false;

                if (isNightly && !latestNightlyMarked)
                {
                    isLatestNightly = true;
                    latestNightlyMarked = true;
                }
                else if (isBeta && !latestBetaMarked)
                {
                    isLatestBeta = true;
                    latestBetaMarked = true;
                }
                else if (!isBeta && !isNightly && !latestStableMarked && !isPrerelease)
                {
                    isLatestStable = true;
                    latestStableMarked = true;
                }

                return new OptiScalerReleaseEntry
                {
                    Version = version,
                    DownloadUrl = downloadUrl,
                    IsBeta = isBeta,
                    IsNightly = isNightly,
                    IsLatestStable = isLatestStable,
                    IsLatestBeta = isLatestBeta,
                    IsLatestNightly = isLatestNightly,
                };
            },
            rethrowOnError: true);
    }

    /// <summary>One unavailable release channel must not hide cached versions from the others.</summary>
    public async Task<List<OptiScalerReleaseEntry>> FetchOptiScalerReleasesSafelyAsync(
        RepositoryConfig config, bool isBeta, bool isNightly = false)
    {
        try
        {
            return await FetchAllReleasesWithUrlAsync(config, isBeta, isNightly);
        }
        catch (Exception ex)
        {
            Log($"[FetchVersions] Keeping cached releases for {config.RepoOwner}/{config.RepoName}: {ex.Message}");
            return new List<OptiScalerReleaseEntry>();
        }
    }

    /// <summary>
    /// Fetches all releases from the official FSR4 FP8 mirror repo (Optiscaler-Extras-FP8),
    /// synced automatically from AMD's FidelityFX-SDK. Every release there is FP8 by
    /// construction, so the variant is forced rather than inferred from release/asset text.
    /// </summary>
    public Task<List<ExtrasReleaseEntry>> FetchExtrasFp8ReleasesAsync()
        => FetchExtrasReleasesFromRepoAsync(_config.OptiScalerExtrasFp8, "ExtrasFp8Versions", forcedVariant: Fsr4DllVariant.Fp8);

    public Task<List<ExtrasReleaseEntry>> FetchExtrasReleasesFromRepoAsync(
        RepositoryConfig config, string logTag, Fsr4DllVariant? forcedVariant)
    {
        bool latestMarked = false;
        return FetchReleasesAsync(
            config, logTag,
            (_, assetUrl) => assetUrl.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                             assetUrl.EndsWith(".7z", StringComparison.OrdinalIgnoreCase),
            (element, version, downloadUrl) =>
            {
                var variantSource = version;
                var releaseName = GitHubReleaseParser.GetReleaseName(element);
                if (releaseName != null) variantSource += " " + releaseName;
                if (downloadUrl != null) variantSource += " " + downloadUrl;

                var entry = new ExtrasReleaseEntry
                {
                    Version = version,
                    DownloadUrl = downloadUrl,
                    IsLatest = !latestMarked,
                    Variant = forcedVariant ?? _policy.InferVariant(variantSource),
                };
                latestMarked = true;
                return entry;
            });
    }

    public Task<List<HelixSRReleaseEntry>> FetchHelixSRReleasesAsync(RepositoryConfig config)
    {
        bool latestMarked = false;
        return FetchReleasesAsync(
            config, "HelixSRVersions",
            (name, _) => name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                         !name.Contains("Desktop", StringComparison.OrdinalIgnoreCase) &&
                         !name.Contains("Scaler", StringComparison.OrdinalIgnoreCase),
            (element, version, downloadUrl) =>
            {
                var url = downloadUrl ?? GitHubReleaseParser.GetZipballUrl(element);
                var isLatest = !latestMarked && !GitHubReleaseParser.IsPrerelease(element);
                if (isLatest) latestMarked = true;
                return new HelixSRReleaseEntry
                {
                    Version = version,
                    DownloadUrl = url,
                    IsLatest = isLatest,
                };
            });
    }

    public Task<List<DlssEnablerMirrorReleaseEntry>> FetchDlssEnablerMirrorReleasesAsync(RepositoryConfig config)
    {
        bool latestMarked = false;
        return FetchReleasesAsync(
            config, "DlssEnablerMirrorVersions",
            (name, _) => name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase),
            (_, version, downloadUrl) =>
            {
                if (downloadUrl == null) return null; // no usable asset — skip this release entirely
                var isLatest = !latestMarked;
                latestMarked = true;
                return new DlssEnablerMirrorReleaseEntry
                {
                    Version = version,
                    DownloadUrl = downloadUrl,
                    IsLatest = isLatest,
                };
            });
    }

    /// <summary>
    /// Fetches recent NVIDIA Streamline SDK releases — same shape as
    /// FetchDlssEnablerMirrorReleasesAsync, called once at startup (CheckForUpdatesAsync) instead
    /// of per-install. Picks the first non-ARM "streamline-sdk-*.zip" asset per release (recent
    /// releases also publish "-aarch64"/"-arm64ec" builds with no bin/x64 directory at all).
    /// </summary>
    public Task<List<StreamlineReleaseEntry>> FetchStreamlineReleasesAsync(RepositoryConfig config)
    {
        bool latestMarked = false;
        return FetchReleasesAsync(
            config, "StreamlineVersions",
            (name, _) => name.StartsWith("streamline-sdk-", StringComparison.OrdinalIgnoreCase) &&
                         name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                         !name.Contains("aarch64", StringComparison.OrdinalIgnoreCase) &&
                         !name.Contains("arm64", StringComparison.OrdinalIgnoreCase),
            (_, version, downloadUrl) =>
            {
                if (downloadUrl == null) return null; // no usable asset — skip this release entirely
                var isLatest = !latestMarked;
                latestMarked = true;
                return new StreamlineReleaseEntry
                {
                    Version = version,
                    DownloadUrl = downloadUrl,
                    IsLatest = isLatest,
                };
            },
            perPage: 10);
    }

    /// <summary>
    /// Fetches all releases from the Fakenvapi repo. Looks for .zip or .7z assets.
    /// </summary>
    public Task<List<FakenvapiReleaseEntry>> FetchFakenvapiReleasesAsync(RepositoryConfig config)
    {
        bool latestMarked = false;
        return FetchReleasesAsync(
            config, "FakenvapiVersions",
            (name, _) => name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                         name.EndsWith(".7z", StringComparison.OrdinalIgnoreCase),
            (element, version, downloadUrl) =>
            {
                var entry = new FakenvapiReleaseEntry
                {
                    Version = version,
                    DownloadUrl = downloadUrl ?? GitHubReleaseParser.GetZipballUrl(element),
                    IsLatest = !latestMarked,
                };
                latestMarked = true;
                return entry;
            });
    }

    public Task<List<OptiPatcherReleaseEntry>> FetchOptiPatcherReleasesAsync(RepositoryConfig config)
    {
        bool latestMarked = false;
        return FetchReleasesAsync(
            config, "OptiPatcherVersions",
            (name, _) => name.EndsWith(".asi", StringComparison.OrdinalIgnoreCase),
            (_, version, downloadUrl) =>
            {
                var entry = new OptiPatcherReleaseEntry
                {
                    Version = version,
                    DownloadUrl = downloadUrl,
                    IsLatest = !latestMarked,
                };
                latestMarked = true;
                return entry;
            });
    }

    public Task<List<XeFGUnlockReleaseEntry>> FetchXeFGUnlockReleasesAsync(RepositoryConfig config)
    {
        bool latestMarked = false;
        return FetchReleasesAsync(
            config, "XeFGUnlockVersions",
            (name, _) => name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase),
            (_, version, downloadUrl) =>
            {
                var entry = new XeFGUnlockReleaseEntry
                {
                    Version = version,
                    DownloadUrl = downloadUrl,
                    IsLatest = !latestMarked,
                };
                latestMarked = true;
                return entry;
            });
    }
}
