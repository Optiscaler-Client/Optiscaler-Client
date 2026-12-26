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
using System.Text.Json;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Pure helpers for reading GitHub's release JSON shapes. Kept BCL-only so every release
/// catalog (components, DLSS-NR, app updates) parses tags and assets the same way and the
/// rules can be unit-tested without HTTP.
/// </summary>
public static class GitHubReleaseParser
{
    /// <summary>Strips a conventional leading "v" from a release tag.</summary>
    public static string NormalizeVersion(string? tag)
    {
        if (string.IsNullOrEmpty(tag)) return "";
        return tag.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? tag.Substring(1) : tag;
    }

    /// <summary>Reads and normalizes <c>tag_name</c>; false when missing or empty.</summary>
    public static bool TryGetVersion(JsonElement release, out string version)
    {
        version = "";
        if (release.ValueKind != JsonValueKind.Object) return false;
        if (!release.TryGetProperty("tag_name", out var tagProp)) return false;
        var tag = tagProp.GetString();
        if (string.IsNullOrEmpty(tag)) return false;
        version = NormalizeVersion(tag);
        return true;
    }

    public static bool IsPrerelease(JsonElement release) =>
        release.ValueKind == JsonValueKind.Object &&
        release.TryGetProperty("prerelease", out var prerelease) &&
        prerelease.ValueKind == JsonValueKind.True;

    public static string? GetReleaseName(JsonElement release) =>
        release.ValueKind == JsonValueKind.Object &&
        release.TryGetProperty("name", out var name) ? name.GetString() : null;

    public static string? GetZipballUrl(JsonElement release) =>
        release.ValueKind == JsonValueKind.Object &&
        release.TryGetProperty("zipball_url", out var zipball) ? zipball.GetString() : null;

    /// <summary>Enumerates the assets that carry a non-empty download URL.</summary>
    public static IEnumerable<(string Name, string Url)> GetAssets(JsonElement release)
    {
        if (release.ValueKind != JsonValueKind.Object ||
            !release.TryGetProperty("assets", out var assets) ||
            assets.ValueKind != JsonValueKind.Array)
            yield break;

        foreach (var asset in assets.EnumerateArray())
        {
            if (asset.ValueKind != JsonValueKind.Object) continue;
            if (!asset.TryGetProperty("browser_download_url", out var urlProp)) continue;
            var url = urlProp.GetString();
            if (string.IsNullOrEmpty(url)) continue;
            var name = asset.TryGetProperty("name", out var nameProp)
                ? nameProp.GetString() ?? ""
                : "";
            yield return (name, url!);
        }
    }

    internal static bool TryMatchAssetUrl(JsonElement asset, string downloadUrl, out string? url)
    {
        url = null;
        if (asset.ValueKind != JsonValueKind.Object) return false;
        if (!asset.TryGetProperty("browser_download_url", out var urlProp) ||
            urlProp.ValueKind != JsonValueKind.String) return false;
        url = urlProp.GetString();
        return string.Equals(url, downloadUrl, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool TryGetAssetUrl(JsonElement asset, out string? url)
    {
        url = null;
        if (asset.ValueKind != JsonValueKind.Object) return false;
        if (!asset.TryGetProperty("browser_download_url", out var urlProp) ||
            urlProp.ValueKind != JsonValueKind.String) return false;
        url = urlProp.GetString();
        return true;
    }

    internal static string? ParseSha256Digest(string? digest)
    {
        const string prefix = "sha256:";
        return !string.IsNullOrEmpty(digest) &&
               digest.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            ? digest[prefix.Length..]
            : null;
    }

    /// <summary>
    /// Reads GitHub's per-asset "digest" field ("sha256:&lt;hex&gt;") for the asset whose
    /// browser_download_url matches <paramref name="assetUrl"/>. Returns null when the publisher
    /// did not provide a SHA-256 digest.
    /// </summary>
    public static string? FindAssetSha256(JsonElement release, string assetUrl)
    {
        if (release.ValueKind != JsonValueKind.Object ||
            !release.TryGetProperty("assets", out var assets) ||
            assets.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var asset in assets.EnumerateArray())
        {
            if (!TryMatchAssetUrl(asset, assetUrl, out _))
                continue;
            if (!asset.TryGetProperty("digest", out var digestProp) ||
                digestProp.ValueKind != JsonValueKind.String)
                return null;
            return ParseSha256Digest(digestProp.GetString());
        }
        return null;
    }

    /// <summary>Returns the first asset accepted by <paramref name="predicate"/>.</summary>
    public static string? SelectAssetUrl(JsonElement release, Func<string, string, bool> predicate)
    {
        foreach (var (name, url) in GetAssets(release))
        {
            if (predicate(name, url)) return url;
        }
        return null;
    }

    /// <summary>First asset whose name ends with one of the archive extensions.</summary>
    public static string? SelectArchiveUrl(JsonElement release, params string[] extensions)
    {
        return SelectAssetUrl(release, (name, _) =>
        {
            foreach (var ext in extensions)
            {
                if (name.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        });
    }

    /// <summary>First asset URL whose path ends with one of the extensions (name-agnostic).</summary>
    public static string? SelectUrlByExtension(JsonElement release, params string[] extensions)
    {
        return SelectAssetUrl(release, (_, url) =>
        {
            foreach (var ext in extensions)
            {
                if (url.EndsWith(ext, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        });
    }

    /// <summary>Reads <c>tag_name</c> from a single-release payload, stripping the "v".</summary>
    public static string? ReadSingleReleaseVersion(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return TryGetVersion(doc.RootElement, out var version) ? version : null;
    }
}
