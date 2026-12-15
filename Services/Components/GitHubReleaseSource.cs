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
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using OptiscalerClient.Models;
using static OptiscalerClient.Helpers.HttpRetryHelper;

namespace OptiscalerClient.Services.Components;

/// <summary>
/// Every GitHub release read for component catalogs and per-version URL resolution. This owns
/// the per-component asset filters and IsLatest marking, so the facade cannot drift from the
/// original channel/sorting rules when it asks for a download URL.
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
                var response = await GetWithRetryAsync(_getClient, apiUrl,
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
                var response = await GetWithRetryAsync(_getClient, url);
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                var doc = JsonDocument.Parse(json);

                if (doc.RootElement.TryGetProperty("tag_name", out var tagName))
                {
                    var version = tagName.GetString();
                    Log($"[ComponentCheck] {componentName} Raw Tag: {version}");
                    // Strip the conventional "v" prefix (e.g. "v0.7.1" → "0.7.1")
                    if (version != null && version.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                        version = version.Substring(1);
                    return version;
                }
            }
            catch (Exception ex)
            {
                Log($"[ComponentCheck] {componentName} failed: {ex.Message}");
            }

            return null;
        }

        public async Task<System.Collections.Generic.List<OptiScalerReleaseEntry>> FetchAllReleasesWithUrlAsync(
            RepositoryConfig config, bool isBeta, bool isNightly = false)
        {
            var entries = new System.Collections.Generic.List<OptiScalerReleaseEntry>();
            var repoLabel = $"{config.RepoOwner}/{config.RepoName}";
            bool latestStableMarked = false;
            bool latestBetaMarked = false;
            bool latestNightlyMarked = false;

            try
            {
                if (string.IsNullOrEmpty(config.RepoOwner) || string.IsNullOrEmpty(config.RepoName))
                {
                    Log($"[FetchVersions] Skipping {repoLabel}: empty config");
                    return entries;
                }

                var url = $"https://api.github.com/repos/{config.RepoOwner}/{config.RepoName}/releases?per_page=30";
                Log($"[FetchVersions] GET {url}");
                var response = await GetWithRetryAsync(_getClient, url);
                Log($"[FetchVersions] {repoLabel} → HTTP {(int)response.StatusCode}");
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                foreach (var element in doc.RootElement.EnumerateArray())
                {
                    if (!element.TryGetProperty("tag_name", out var tagName)) continue;
                    var version = tagName.GetString();
                    if (string.IsNullOrEmpty(version)) continue;

                    if (version.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                        version = version.Substring(1);

                    // Find best download URL from assets
                    string? downloadUrl = null;
                    if (element.TryGetProperty("assets", out var assets))
                    {
                        foreach (var asset in assets.EnumerateArray())
                        {
                            if (asset.TryGetProperty("browser_download_url", out var urlProp))
                            {
                                var assetUrl = urlProp.GetString();
                                if (assetUrl != null &&
                                    (assetUrl.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                                     assetUrl.EndsWith(".7z", StringComparison.OrdinalIgnoreCase)))
                                {
                                    downloadUrl = assetUrl;
                                    break;
                                }
                            }
                        }
                    }

                    bool isPrerelease = element.TryGetProperty("prerelease", out var pr) && pr.GetBoolean();

                    bool isThisLatestStable = false;
                    bool isThisLatestBeta = false;
                    bool isThisLatestNightly = false;

                    if (isNightly)
                    {
                        if (!latestNightlyMarked)
                        {
                            isThisLatestNightly = true;
                            latestNightlyMarked = true;
                        }
                    }
                    else if (isBeta)
                    {
                        if (!latestBetaMarked)
                        {
                            isThisLatestBeta = true;
                            latestBetaMarked = true;
                        }
                    }
                    else
                    {
                        if (!latestStableMarked && !isPrerelease)
                        {
                            isThisLatestStable = true;
                            latestStableMarked = true;
                        }
                    }

                    entries.Add(new OptiScalerReleaseEntry
                    {
                        Version = version,
                        DownloadUrl = downloadUrl,
                        IsBeta = isBeta,
                        IsNightly = isNightly,
                        IsLatestStable = isThisLatestStable,
                        IsLatestBeta = isThisLatestBeta,
                        IsLatestNightly = isThisLatestNightly,
                    });
                }

                Log($"[FetchVersions] {repoLabel} → {entries.Count} release(s) fetched");
            }
            catch (Exception ex)
            {
                Log($"[FetchVersions] {repoLabel} → ERROR: {ex.Message}");
                throw; // Let CheckForUpdatesAsync handle the fallback
            }

            return entries;
        }

        /// <summary>One unavailable release channel must not hide cached versions from the others.</summary>
        public async Task<System.Collections.Generic.List<OptiScalerReleaseEntry>> FetchOptiScalerReleasesSafelyAsync(
            RepositoryConfig config, bool isBeta, bool isNightly = false)
        {
            try
            {
                return await FetchAllReleasesWithUrlAsync(config, isBeta, isNightly);
            }
            catch (Exception ex)
            {
                Log($"[FetchVersions] Keeping cached releases for {config.RepoOwner}/{config.RepoName}: {ex.Message}");
                return new System.Collections.Generic.List<OptiScalerReleaseEntry>();
            }
        }

        /// <summary>
        /// Fetches all releases from the official FSR4 FP8 mirror repo (Optiscaler-Extras-FP8),
        /// synced automatically from AMD's FidelityFX-SDK. Every release there is FP8 by
        /// construction, so the variant is forced rather than inferred from release/asset text.
        /// </summary>
        public Task<System.Collections.Generic.List<ExtrasReleaseEntry>> FetchExtrasFp8ReleasesAsync()
            => FetchExtrasReleasesFromRepoAsync(_config.OptiScalerExtrasFp8, "ExtrasFp8Versions", forcedVariant: Fsr4DllVariant.Fp8);

        public async Task<System.Collections.Generic.List<ExtrasReleaseEntry>> FetchExtrasReleasesFromRepoAsync(
            RepositoryConfig config, string logTag, Fsr4DllVariant? forcedVariant)
        {
            var entries = new System.Collections.Generic.List<ExtrasReleaseEntry>();
            var repoLabel = $"{config.RepoOwner}/{config.RepoName}";

            try
            {
                if (string.IsNullOrEmpty(config.RepoOwner) || string.IsNullOrEmpty(config.RepoName))
                {
                    Log($"[{logTag}] Skipping {repoLabel}: empty config");
                    return entries;
                }

                var url = $"https://api.github.com/repos/{config.RepoOwner}/{config.RepoName}/releases?per_page=30";
                var response = await GetWithRetryAsync(_getClient, url);
                Log($"[{logTag}] GET {url} → HTTP {(int)response.StatusCode}");
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                bool latestMarked = false;

                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                {
                    Log($"[{logTag}] ERROR: Expected JSON array, got {doc.RootElement.ValueKind}");
                    return entries;
                }

                foreach (var element in doc.RootElement.EnumerateArray())
                {
                    if (!element.TryGetProperty("tag_name", out var tagName))
                    {
                        Log($"[{logTag}] Skipping release: no tag_name");
                        continue;
                    }

                    var version = tagName.GetString();
                    if (string.IsNullOrEmpty(version))
                    {
                        Log($"[{logTag}] Skipping release: empty tag_name");
                        continue;
                    }

                    if (version.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                        version = version.Substring(1);

                    // Get download URL (first .zip or .7z asset) and enough release metadata
                    // to identify FP8/INT8 when a repository publishes both variants.
                    string? downloadUrl = null;
                    var variantSource = version;
                    if (element.TryGetProperty("name", out var releaseName))
                        variantSource += " " + releaseName.GetString();
                    if (element.TryGetProperty("assets", out var assets))
                    {
                        foreach (var asset in assets.EnumerateArray())
                        {
                            if (asset.TryGetProperty("browser_download_url", out var urlProp))
                            {
                                var assetUrl = urlProp.GetString();
                                if (assetUrl != null &&
                                    (assetUrl.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                                     assetUrl.EndsWith(".7z", StringComparison.OrdinalIgnoreCase)))
                                {
                                    downloadUrl = assetUrl;
                                    variantSource += " " + assetUrl;
                                    break;
                                }
                            }
                        }
                    }

                    entries.Add(new ExtrasReleaseEntry
                    {
                        Version = version,
                        DownloadUrl = downloadUrl,
                        IsLatest = !latestMarked,
                        Variant = forcedVariant ?? _policy.InferVariant(variantSource),
                    });
                    latestMarked = true;
                }

                Log($"[{logTag}] {repoLabel} → {entries.Count} release(s)");
            }
            catch (Exception ex)
            {
                Log($"[{logTag}] {repoLabel} → ERROR: {ex.Message}");
                // Do NOT rethrow — return empty list so the rest of CheckForUpdatesAsync continues normally
            }

            return entries;
        }

        public async Task<System.Collections.Generic.List<HelixSRReleaseEntry>> FetchHelixSRReleasesAsync(RepositoryConfig config)
        {
            var entries = new System.Collections.Generic.List<HelixSRReleaseEntry>();
            var repoLabel = $"{config.RepoOwner}/{config.RepoName}";

            try
            {
                if (string.IsNullOrEmpty(config.RepoOwner) || string.IsNullOrEmpty(config.RepoName))
                {
                    Log($"[HelixSRVersions] Skipping {repoLabel}: empty config");
                    return entries;
                }

                var url = $"https://api.github.com/repos/{config.RepoOwner}/{config.RepoName}/releases?per_page=30";
                var response = await GetWithRetryAsync(_getClient, url);
                Log($"[HelixSRVersions] GET {url} → HTTP {(int)response.StatusCode}");
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                bool latestMarked = false;

                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                {
                    Log($"[HelixSRVersions] ERROR: Expected JSON array, got {doc.RootElement.ValueKind}");
                    return entries;
                }

                foreach (var element in doc.RootElement.EnumerateArray())
                {
                    if (!element.TryGetProperty("tag_name", out var tagName)) continue;
                    var version = tagName.GetString();
                    if (string.IsNullOrEmpty(version)) continue;

                    if (version.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                        version = version.Substring(1);

                    string? downloadUrl = null;
                    if (element.TryGetProperty("assets", out var assets))
                    {
                        foreach (var asset in assets.EnumerateArray())
                        {
                            if (asset.TryGetProperty("browser_download_url", out var urlProp) &&
                                asset.TryGetProperty("name", out var nameProp))
                            {
                                var assetName = nameProp.GetString() ?? "";
                                var assetUrl = urlProp.GetString();
                                if (assetUrl != null &&
                                    assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                                    !assetName.Contains("Desktop", StringComparison.OrdinalIgnoreCase) &&
                                    !assetName.Contains("Scaler", StringComparison.OrdinalIgnoreCase))
                                {
                                    downloadUrl = assetUrl;
                                    break;
                                }
                            }
                        }
                    }

                    if (downloadUrl == null && element.TryGetProperty("zipball_url", out var zipballProp))
                        downloadUrl = zipballProp.GetString();

                    bool prerelease = element.TryGetProperty("prerelease", out var prProp) && prProp.ValueKind == JsonValueKind.True;
                    bool isLatest = !latestMarked && !prerelease;

                    entries.Add(new HelixSRReleaseEntry
                    {
                        Version = version,
                        DownloadUrl = downloadUrl,
                        IsLatest = isLatest,
                    });
                    if (isLatest) latestMarked = true;
                }

                Log($"[HelixSRVersions] {repoLabel} → {entries.Count} release(s)");
            }
            catch (Exception ex)
            {
                Log($"[HelixSRVersions] {repoLabel} → ERROR: {ex.Message}");
            }

            return entries;
        }

        public async Task<System.Collections.Generic.List<DlssEnablerMirrorReleaseEntry>> FetchDlssEnablerMirrorReleasesAsync(RepositoryConfig config)
        {
            var entries = new System.Collections.Generic.List<DlssEnablerMirrorReleaseEntry>();
            var repoLabel = $"{config.RepoOwner}/{config.RepoName}";

            try
            {
                if (string.IsNullOrEmpty(config.RepoOwner) || string.IsNullOrEmpty(config.RepoName))
                {
                    Log($"[DlssEnablerMirrorVersions] Skipping {repoLabel}: empty config");
                    return entries;
                }

                var url = $"https://api.github.com/repos/{config.RepoOwner}/{config.RepoName}/releases?per_page=30";
                var response = await GetWithRetryAsync(_getClient, url);
                Log($"[DlssEnablerMirrorVersions] GET {url} → HTTP {(int)response.StatusCode}");
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                bool latestMarked = false;

                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                {
                    Log($"[DlssEnablerMirrorVersions] ERROR: Expected JSON array, got {doc.RootElement.ValueKind}");
                    return entries;
                }

                foreach (var element in doc.RootElement.EnumerateArray())
                {
                    if (!element.TryGetProperty("tag_name", out var tagName)) continue;
                    var version = tagName.GetString();
                    if (string.IsNullOrEmpty(version)) continue;

                    if (version.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                        version = version.Substring(1);

                    string? downloadUrl = null;
                    if (element.TryGetProperty("assets", out var assets))
                    {
                        foreach (var asset in assets.EnumerateArray())
                        {
                            if (asset.TryGetProperty("browser_download_url", out var urlProp) &&
                                asset.TryGetProperty("name", out var nameProp))
                            {
                                var assetName = nameProp.GetString() ?? "";
                                var assetUrl = urlProp.GetString();
                                if (assetUrl != null && assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                                {
                                    downloadUrl = assetUrl;
                                    break;
                                }
                            }
                        }
                    }
                    if (downloadUrl == null) continue; // no usable asset — skip this release entirely

                    entries.Add(new DlssEnablerMirrorReleaseEntry
                    {
                        Version = version,
                        DownloadUrl = downloadUrl,
                        IsLatest = !latestMarked,
                    });
                    latestMarked = true;
                }

                Log($"[DlssEnablerMirrorVersions] {repoLabel} → {entries.Count} release(s)");
            }
            catch (Exception ex)
            {
                Log($"[DlssEnablerMirrorVersions] {repoLabel} → ERROR: {ex.Message}");
            }

            return entries;
        }

        /// <summary>
        /// Fetches recent NVIDIA Streamline SDK releases — same shape as
        /// FetchDlssEnablerMirrorReleasesAsync, called once at startup (CheckForUpdatesAsync) instead
        /// of per-install. Picks the first non-ARM "streamline-sdk-*.zip" asset per release (recent
        /// releases also publish "-aarch64"/"-arm64ec" builds with no bin/x64 directory at all).
        /// </summary>
        public async Task<System.Collections.Generic.List<StreamlineReleaseEntry>> FetchStreamlineReleasesAsync(RepositoryConfig config)
        {
            var entries = new System.Collections.Generic.List<StreamlineReleaseEntry>();
            var repoLabel = $"{config.RepoOwner}/{config.RepoName}";

            try
            {
                if (string.IsNullOrEmpty(config.RepoOwner) || string.IsNullOrEmpty(config.RepoName))
                {
                    Log($"[StreamlineVersions] Skipping {repoLabel}: empty config");
                    return entries;
                }

                var url = $"https://api.github.com/repos/{config.RepoOwner}/{config.RepoName}/releases?per_page=10";
                var response = await GetWithRetryAsync(_getClient, url);
                Log($"[StreamlineVersions] GET {url} → HTTP {(int)response.StatusCode}");
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                bool latestMarked = false;

                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                {
                    Log($"[StreamlineVersions] ERROR: Expected JSON array, got {doc.RootElement.ValueKind}");
                    return entries;
                }

                foreach (var element in doc.RootElement.EnumerateArray())
                {
                    if (!element.TryGetProperty("tag_name", out var tagName)) continue;
                    var version = tagName.GetString();
                    if (string.IsNullOrEmpty(version)) continue;

                    if (version.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                        version = version.Substring(1);

                    string? downloadUrl = null;
                    if (element.TryGetProperty("assets", out var assets))
                    {
                        foreach (var asset in assets.EnumerateArray())
                        {
                            if (!asset.TryGetProperty("name", out var nameProp) ||
                                !asset.TryGetProperty("browser_download_url", out var urlProp))
                                continue;
                            var assetName = nameProp.GetString() ?? "";
                            var assetUrl = urlProp.GetString();
                            if (assetUrl != null &&
                                assetName.StartsWith("streamline-sdk-", StringComparison.OrdinalIgnoreCase) &&
                                assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                                !assetName.Contains("aarch64", StringComparison.OrdinalIgnoreCase) &&
                                !assetName.Contains("arm64", StringComparison.OrdinalIgnoreCase))
                            {
                                downloadUrl = assetUrl;
                                break;
                            }
                        }
                    }
                    if (downloadUrl == null) continue; // no usable asset — skip this release entirely

                    entries.Add(new StreamlineReleaseEntry
                    {
                        Version = version,
                        DownloadUrl = downloadUrl,
                        IsLatest = !latestMarked,
                    });
                    latestMarked = true;
                }

                Log($"[StreamlineVersions] {repoLabel} → {entries.Count} release(s)");
            }
            catch (Exception ex)
            {
                Log($"[StreamlineVersions] {repoLabel} → ERROR: {ex.Message}");
            }

            return entries;
        }

        /// <summary>
        /// Fetches all releases from the Fakenvapi repo. Looks for .zip or .7z assets.
        /// </summary>
        public async Task<System.Collections.Generic.List<FakenvapiReleaseEntry>> FetchFakenvapiReleasesAsync(RepositoryConfig config)
        {
            var entries = new System.Collections.Generic.List<FakenvapiReleaseEntry>();
            var repoLabel = $"{config.RepoOwner}/{config.RepoName}";

            try
            {
                if (string.IsNullOrEmpty(config.RepoOwner) || string.IsNullOrEmpty(config.RepoName))
                {
                    Log($"[FakenvapiVersions] Skipping {repoLabel}: empty config");
                    return entries;
                }

                var url = $"https://api.github.com/repos/{config.RepoOwner}/{config.RepoName}/releases?per_page=30";
                var response = await GetWithRetryAsync(_getClient, url);
                Log($"[FakenvapiVersions] GET {url} → HTTP {(int)response.StatusCode}");
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                bool latestMarked = false;

                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                {
                    Log($"[FakenvapiVersions] ERROR: Expected JSON array, got {doc.RootElement.ValueKind}");
                    return entries;
                }

                foreach (var element in doc.RootElement.EnumerateArray())
                {
                    if (!element.TryGetProperty("tag_name", out var tagName)) continue;
                    var version = tagName.GetString();
                    if (string.IsNullOrEmpty(version)) continue;

                    if (version.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                        version = version.Substring(1);

                    // Look for a .zip or .7z asset
                    string? downloadUrl = null;
                    if (element.TryGetProperty("assets", out var assets))
                    {
                        foreach (var asset in assets.EnumerateArray())
                        {
                            if (asset.TryGetProperty("browser_download_url", out var urlProp) &&
                                asset.TryGetProperty("name", out var nameProp))
                            {
                                var assetName = nameProp.GetString() ?? "";
                                var assetUrl  = urlProp.GetString();
                                if (assetUrl != null &&
                                    (assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                                     assetName.EndsWith(".7z", StringComparison.OrdinalIgnoreCase)))
                                {
                                    downloadUrl = assetUrl;
                                    break;
                                }
                            }
                        }
                    }

                    // Fallback to zipball_url
                    if (downloadUrl == null && element.TryGetProperty("zipball_url", out var zipballProp))
                        downloadUrl = zipballProp.GetString();

                    bool isLatest = !latestMarked;

                    entries.Add(new FakenvapiReleaseEntry
                    {
                        Version = version,
                        DownloadUrl = downloadUrl,
                        IsLatest = isLatest,
                    });
                    latestMarked = true;
                }

                Log($"[FakenvapiVersions] {repoLabel} → {entries.Count} release(s)");
            }
            catch (Exception ex)
            {
                Log($"[FakenvapiVersions] {repoLabel} → ERROR: {ex.Message}");
            }

            return entries;
        }

        public async Task<System.Collections.Generic.List<OptiPatcherReleaseEntry>> FetchOptiPatcherReleasesAsync(RepositoryConfig config)
        {
            var entries = new System.Collections.Generic.List<OptiPatcherReleaseEntry>();
            var repoLabel = $"{config.RepoOwner}/{config.RepoName}";

            try
            {
                if (string.IsNullOrEmpty(config.RepoOwner) || string.IsNullOrEmpty(config.RepoName))
                {
                    Log($"[OptiPatcherVersions] Skipping {repoLabel}: empty config");
                    return entries;
                }

                var url = $"https://api.github.com/repos/{config.RepoOwner}/{config.RepoName}/releases?per_page=30";
                var response = await GetWithRetryAsync(_getClient, url);
                Log($"[OptiPatcherVersions] GET {url} → HTTP {(int)response.StatusCode}");
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                bool latestMarked = false;

                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                {
                    Log($"[OptiPatcherVersions] ERROR: Expected JSON array, got {doc.RootElement.ValueKind}");
                    return entries;
                }

                foreach (var element in doc.RootElement.EnumerateArray())
                {
                    if (!element.TryGetProperty("tag_name", out var tagName)) continue;
                    var version = tagName.GetString();
                    if (string.IsNullOrEmpty(version)) continue;

                    if (version.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                        version = version.Substring(1);

                    // Look for OptiPatcher.asi asset
                    string? downloadUrl = null;
                    if (element.TryGetProperty("assets", out var assets))
                    {
                        foreach (var asset in assets.EnumerateArray())
                        {
                            if (asset.TryGetProperty("browser_download_url", out var urlProp) &&
                                asset.TryGetProperty("name", out var nameProp))
                            {
                                var assetName = nameProp.GetString() ?? "";
                                var assetUrl  = urlProp.GetString();
                                if (assetUrl != null &&
                                    assetName.EndsWith(".asi", StringComparison.OrdinalIgnoreCase))
                                {
                                    downloadUrl = assetUrl;
                                    break;
                                }
                            }
                        }
                    }

                    // Mark the first entry in the sorted list as latest
                    bool isLatest = !latestMarked;

                    entries.Add(new OptiPatcherReleaseEntry
                    {
                        Version = version,
                        DownloadUrl = downloadUrl,
                        IsLatest = isLatest,
                    });
                    latestMarked = true;
                }

                Log($"[OptiPatcherVersions] {repoLabel} → {entries.Count} release(s)");
            }
            catch (Exception ex)
            {
                Log($"[OptiPatcherVersions] {repoLabel} → ERROR: {ex.Message}");
                // Do NOT rethrow — return empty list so CheckForUpdatesAsync continues
            }

            return entries;
        }

        public async Task<System.Collections.Generic.List<XeFGUnlockReleaseEntry>> FetchXeFGUnlockReleasesAsync(RepositoryConfig config)
        {
            var entries = new System.Collections.Generic.List<XeFGUnlockReleaseEntry>();
            var repoLabel = $"{config.RepoOwner}/{config.RepoName}";

            try
            {
                if (string.IsNullOrEmpty(config.RepoOwner) || string.IsNullOrEmpty(config.RepoName))
                {
                    Log($"[XeFGUnlockVersions] Skipping {repoLabel}: empty config");
                    return entries;
                }

                var url = $"https://api.github.com/repos/{config.RepoOwner}/{config.RepoName}/releases?per_page=30";
                var response = await GetWithRetryAsync(_getClient, url);
                Log($"[XeFGUnlockVersions] GET {url} → HTTP {(int)response.StatusCode}");
                response.EnsureSuccessStatusCode();

                var json = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(json);
                bool latestMarked = false;

                if (doc.RootElement.ValueKind != JsonValueKind.Array)
                {
                    Log($"[XeFGUnlockVersions] ERROR: Expected JSON array, got {doc.RootElement.ValueKind}");
                    return entries;
                }

                foreach (var element in doc.RootElement.EnumerateArray())
                {
                    if (!element.TryGetProperty("tag_name", out var tagName)) continue;
                    var version = tagName.GetString();
                    if (string.IsNullOrEmpty(version)) continue;

                    if (version.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                        version = version.Substring(1);

                    string? downloadUrl = null;
                    if (element.TryGetProperty("assets", out var assets))
                    {
                        foreach (var asset in assets.EnumerateArray())
                        {
                            if (asset.TryGetProperty("browser_download_url", out var urlProp) &&
                                asset.TryGetProperty("name", out var nameProp))
                            {
                                var assetName = nameProp.GetString() ?? "";
                                var assetUrl  = urlProp.GetString();
                                if (assetUrl != null &&
                                    assetName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                                {
                                    downloadUrl = assetUrl;
                                    break;
                                }
                            }
                        }
                    }

                    bool isLatest = !latestMarked;

                    entries.Add(new XeFGUnlockReleaseEntry
                    {
                        Version = version,
                        DownloadUrl = downloadUrl,
                        IsLatest = isLatest,
                    });
                    latestMarked = true;
                }

                Log($"[XeFGUnlockVersions] {repoLabel} → {entries.Count} release(s)");
            }
            catch (Exception ex)
            {
                Log($"[XeFGUnlockVersions] {repoLabel} → ERROR: {ex.Message}");
                // Do NOT rethrow — return empty list so CheckForUpdatesAsync continues
            }

            return entries;
        }
}
