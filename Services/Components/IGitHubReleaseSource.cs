// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services.Components;

/// <summary>
/// All GitHub reads for component releases. The per-component asset filters and IsLatest
/// marking stay here, so callers cannot accidentally reorder a channel's version list.
/// </summary>
public interface IGitHubReleaseSource
{
    Task<HttpResponseMessage> GetAsync(string url, int maxRetries = 3, int timeoutSeconds = 30);

    Task<string?> CheckComponentUpdateAsync(string componentName, RepositoryConfig config);

    Task<List<OptiScalerReleaseEntry>> FetchAllReleasesWithUrlAsync(
        RepositoryConfig config, bool isBeta, bool isNightly = false);

    Task<List<OptiScalerReleaseEntry>> FetchOptiScalerReleasesSafelyAsync(
        RepositoryConfig config, bool isBeta, bool isNightly = false);

    Task<List<ExtrasReleaseEntry>> FetchExtrasReleasesAsync(
        RepositoryConfig config, string logTag, Fsr4DllVariant? forcedVariant);

    Task<List<HelixSRReleaseEntry>> FetchHelixSRReleasesAsync(RepositoryConfig config);
    Task<List<FakenvapiReleaseEntry>> FetchFakenvapiReleasesAsync(RepositoryConfig config);
    Task<List<OptiPatcherReleaseEntry>> FetchOptiPatcherReleasesAsync(RepositoryConfig config);
    Task<List<XeFGUnlockReleaseEntry>> FetchXeFGUnlockReleasesAsync(RepositoryConfig config);
    Task<List<DlssEnablerMirrorReleaseEntry>> FetchDlssEnablerMirrorReleasesAsync(RepositoryConfig config);
    Task<List<StreamlineReleaseEntry>> FetchStreamlineReleasesAsync(RepositoryConfig config);

    /// <summary>Resolves a release by tag, returning the asset URL and the raw JSON used for
    /// checksum verification. <paramref name="assetSelector"/> picks the usable asset from a
    /// release object; null means keep trying the next tag prefix.</summary>
    Task<(string? Url, string? Json)> ResolveReleaseAssetAsync(
        RepositoryConfig config,
        string version,
        IEnumerable<string> tagPrefixes,
        System.Func<JsonElement, string?> assetSelector,
        string label,
        int maxRetries = 2,
        int timeoutSeconds = 15);
}
