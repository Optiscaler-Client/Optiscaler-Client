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
using System.Text.Json;

namespace OptiscalerClient.Services.Components;

/// <summary>
/// The asset filters each component used to inline in its own lookup. Keeping them here means
/// every component asks the same release source for the same kind of downloadable asset.
/// </summary>
public static class ReleaseAssetSelector
{
    public static string? ZipOr7z(JsonElement release) => FirstAsset(release,
        name => name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                name.EndsWith(".7z", StringComparison.OrdinalIgnoreCase), matchUrl: true);

    public static string? ZipOr7zOrZipball(JsonElement release) =>
        ZipOr7z(release)
        ?? (release.TryGetProperty("zipball_url", out var zipball) ? zipball.GetString() : null);

    public static string? Zip(JsonElement release) => FirstAsset(release,
        name => name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase), matchUrl: true);

    public static string? Asi(JsonElement release) => FirstAsset(release,
        name => name.EndsWith(".asi", StringComparison.OrdinalIgnoreCase));

    public static string? HelixZip(JsonElement release) => FirstAsset(release,
        name => name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                !name.Contains("Desktop", StringComparison.OrdinalIgnoreCase) &&
                !name.Contains("Scaler", StringComparison.OrdinalIgnoreCase));

    public static string? StreamlineZip(JsonElement release) => FirstAsset(release,
        name => name.StartsWith("streamline-sdk-", StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                !name.Contains("aarch64", StringComparison.OrdinalIgnoreCase) &&
                !name.Contains("arm64", StringComparison.OrdinalIgnoreCase));

    /// <summary>Picks the first asset whose name or URL satisfies the filter. The URL check
    /// preserves the original OptiScaler/Extras behaviour for assets without a "name" field.</summary>
    private static string? FirstAsset(
        JsonElement release, Func<string, bool> matches, bool matchUrl = false)
    {
        if (!release.TryGetProperty("assets", out var assets)) return null;
        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var nameProp) ? nameProp.GetString() : null;
            var url = asset.TryGetProperty("browser_download_url", out var urlProp)
                ? urlProp.GetString()
                : null;
            if (string.IsNullOrWhiteSpace(url)) continue;
            if ((!string.IsNullOrWhiteSpace(name) && matches(name)) || (matchUrl && matches(url)))
                return url;
        }
        return null;
    }
}
