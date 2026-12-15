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

using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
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
