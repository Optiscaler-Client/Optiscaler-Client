// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.RegularExpressions;
using OptiscalerClient.Helpers;

namespace OptiscalerClient.Services.DlssNr;

/// <summary>Shared GitHub tag lookup and cache-move helpers for the release policies.</summary>
internal static class ReleasePolicyHelpers
{
    private static async Task<string?> TryGetTextAsync(
        Func<string, int, int, Task<HttpResponseMessage>> getAsync, string url, int maxRetries)
    {
        using var resp = await getAsync(url, maxRetries, 15);
        return resp.IsSuccessStatusCode ? await resp.Content.ReadAsStringAsync() : null;
    }

    public static async Task<List<(string Name, string Url)>?> TryGetTagAssetsAsync(
        Func<string, int, int, Task<HttpResponseMessage>> getAsync, string apiUrl)
    {
        var text = await TryGetTextAsync(getAsync, apiUrl, 2);
        if (text == null) return null;
        using var doc = JsonDocument.Parse(text);
        return GitHubReleaseParser.GetAssets(doc.RootElement).ToList();
    }

    public static Task<string?> TryGetStringAsync(
        Func<string, int, int, Task<HttpResponseMessage>> getAsync, string url, int maxRetries = 1)
        => TryGetTextAsync(getAsync, url, maxRetries);

    public static (string? Name, string? Url) FindAsset(JsonElement release, Func<string, bool> match)
    {
        foreach (var (name, url) in GitHubReleaseParser.GetAssets(release))
            if (match(name)) return (name, url);
        return (null, null);
    }

    public static Task<string> MoveToCacheAsync(string downloadedPath, string destDir, string fileName)
    {
        var destPath = Path.Combine(destDir, fileName);
        File.Move(downloadedPath, destPath, overwrite: true);
        return Task.FromResult(destPath);
    }
}

/// <summary>danielblnc/DLSS-NR-on-AMD: the first .exe asset, checksum in a SHA256SUMS-style file.</summary>
public sealed class DlssNrOnAmdReleasePolicy : IReleaseAssetPolicy
{
    public const string SetupExeName = "dlssnr_on_amd_setup.exe";

    public string Owner => "danielblnc";
    public string Repo => "DLSS-NR-on-AMD";
    public string Label => "DlssNrOnAmd";
    public string CacheFileName => SetupExeName;
    public string MissingAssetMessage => "Release not found or has no .exe asset.";
    public TimeSpan CacheTtl => TimeSpan.FromHours(12);
    public bool PreferCacheOnEmptyResponse => true;
    public ReleaseChecksumSource ChecksumSource => ReleaseChecksumSource.SumsFile;
    public ReleaseDownloadTempLayout TempLayout => ReleaseDownloadTempLayout.SiblingTemp;

    public bool TrySelectRelease(JsonElement releaseElement, out DlssNrOnAmdRelease? release)
    {
        release = null;
        if (!GitHubReleaseParser.TryGetVersion(releaseElement, out var version)) return false;

        var (exeName, exeUrl) = ReleasePolicyHelpers.FindAsset(
            releaseElement, name => name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
        if (exeUrl == null || exeName == null) return false;

        // Prefer GitHub's asset digest; older/cached listings without one fall back to the
        // checksums file fetched at download time by ResolveChecksumAsync.
        var digest = GitHubReleaseParser.FindAssetSha256(releaseElement, exeUrl);
        release = new DlssNrOnAmdRelease(version, exeUrl, exeName, digest);
        return true;
    }

    public async Task<string?> ResolveChecksumAsync(
        DlssNrOnAmdRelease release,
        Func<string, int, int, Task<HttpResponseMessage>> getAsync,
        IDiagnosticSink log)
    {
        foreach (var prefix in new[] { "v", "" })
        {
            try
            {
                var apiUrl = $"https://api.github.com/repos/{Owner}/{Repo}/releases/tags/{prefix}{release.Version}";
                var assets = await ReleasePolicyHelpers.TryGetTagAssetsAsync(getAsync, apiUrl);
                if (assets == null) continue;

                foreach (var (name, assetUrl) in assets)
                {
                    var isChecksumsFile =
                        name.Contains("sha256", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "checksums.txt", StringComparison.OrdinalIgnoreCase);
                    if (!isChecksumsFile ||
                        !(name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || !name.Contains('.')))
                        continue;

                    var checksumText = await ReleasePolicyHelpers.TryGetStringAsync(getAsync, assetUrl);
                    if (checksumText == null) continue;
                    var sha256 = ChecksumFileParser.FindSha256(checksumText, release.AssetName);
                    if (sha256 != null) return sha256;
                }
            }
            catch (Exception ex)
            {
                log.Log($"[{Label}] Checksum lookup for v{release.Version} failed: {ex.Message}");
            }
        }
        return null;
    }

    public Task<string> FinishDownloadAsync(string downloadedPath, string destDir, DlssNrOnAmdRelease release)
        => ReleasePolicyHelpers.MoveToCacheAsync(downloadedPath, destDir, CacheFileName);

    public void CleanupFailedDownload(string destDir) { }
}

/// <summary>bulacha3's Linux fork: one exact tar.gz asset, checksum in its ".sha256" sidecar.</summary>
public sealed class DlssNrLinuxReleasePolicy : IReleaseAssetPolicy
{
    public const string AssetName = "dlssnr-linux-portable.tar.gz";

    public string Owner => "bulacha3";
    public string Repo => "DLSS-NR-on-AMD-Linux";
    public string Label => "DlssNrLinuxWrapper";
    public string CacheFileName => AssetName;
    public string MissingAssetMessage => "Release not found or has no usable asset.";
    public TimeSpan CacheTtl => TimeSpan.FromHours(12);
    public bool PreferCacheOnEmptyResponse => false;
    public ReleaseChecksumSource ChecksumSource => ReleaseChecksumSource.Sidecar;
    public ReleaseDownloadTempLayout TempLayout => ReleaseDownloadTempLayout.SiblingTemp;

    public bool TrySelectRelease(JsonElement releaseElement, out DlssNrOnAmdRelease? release)
    {
        release = null;
        if (!releaseElement.TryGetProperty("tag_name", out var tagProp)) return false;
        var version = tagProp.GetString();
        if (string.IsNullOrEmpty(version)) return false;

        var (_, tarUrl) = ReleasePolicyHelpers.FindAsset(
            releaseElement, name => string.Equals(name, AssetName, StringComparison.OrdinalIgnoreCase));
        if (tarUrl == null) return false;

        release = new DlssNrOnAmdRelease(version, tarUrl, AssetName,
            GitHubReleaseParser.FindAssetSha256(releaseElement, tarUrl));
        return true;
    }

    public async Task<string?> ResolveChecksumAsync(
        DlssNrOnAmdRelease release,
        Func<string, int, int, Task<HttpResponseMessage>> getAsync,
        IDiagnosticSink log)
    {
        try
        {
            var apiUrl = $"https://api.github.com/repos/{Owner}/{Repo}/releases/tags/{release.Version}";
            var assets = await ReleasePolicyHelpers.TryGetTagAssetsAsync(getAsync, apiUrl);
            if (assets == null) return null;

            foreach (var (name, assetUrl) in assets)
            {
                if (!string.Equals(name, AssetName + ".sha256", StringComparison.OrdinalIgnoreCase))
                    continue;

                var text = await ReleasePolicyHelpers.TryGetStringAsync(getAsync, assetUrl);
                if (text == null) continue;
                // Sidecar format is "<hash>  <filename>" (verified against the real asset in this
                // project's context/dlssnr-on-amd-linux-setup.md investigation).
                return text.Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault();
            }
        }
        catch (Exception ex)
        {
            log.Log($"[{Label}] Checksum lookup for {release.Version} failed: {ex.Message}");
        }
        return null;
    }

    public Task<string> FinishDownloadAsync(string downloadedPath, string destDir, DlssNrOnAmdRelease release)
        => ReleasePolicyHelpers.MoveToCacheAsync(downloadedPath, destDir, CacheFileName);

    public void CleanupFailedDownload(string destDir) { }
}

/// <summary>GoldenNights/AMD-NR-bridge: the "AMD-NR-bridge-*.zip" asset, checksum in release notes.</summary>
public sealed class AmdNrBridgeReleasePolicy : IReleaseAssetPolicy
{
    public const string AssetPrefix = "AMD-NR-bridge-";
    public const string BridgeAsiFileName = "AMD-NR-bridge.asi";

    public string Owner => "GoldenNights";
    public string Repo => "AMD-NR-bridge";
    public string Label => "AmdNrBridge";
    public string CacheFileName => BridgeAsiFileName;
    public string MissingAssetMessage => "Release not found or has no AMD-NR-bridge .zip asset.";
    public TimeSpan CacheTtl => TimeSpan.FromHours(12);
    public bool PreferCacheOnEmptyResponse => false;
    public ReleaseChecksumSource ChecksumSource => ReleaseChecksumSource.ReleaseBody;
    public ReleaseDownloadTempLayout TempLayout => ReleaseDownloadTempLayout.TemporaryZip;

    public bool TrySelectRelease(JsonElement releaseElement, out DlssNrOnAmdRelease? release)
    {
        release = null;
        if (releaseElement.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True)
            return false;
        if (!GitHubReleaseParser.TryGetVersion(releaseElement, out var version)) return false;

        var (zipName, zipUrl) = ReleasePolicyHelpers.FindAsset(releaseElement,
            name => name.StartsWith(AssetPrefix, StringComparison.OrdinalIgnoreCase) &&
                    name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
        if (zipUrl == null || zipName == null) return false;

        var body = releaseElement.TryGetProperty("body", out var bodyProp) ? bodyProp.GetString() : null;
        var digest = GitHubReleaseParser.FindAssetSha256(releaseElement, zipUrl);
        release = new DlssNrOnAmdRelease(version, zipUrl, zipName,
            digest ?? ExtractSha256FromBody(body, zipName));
        return true;
    }

    /// <summary>Finds the SHA-256 published for <paramref name="assetName"/> in a release's notes
    /// ("SHA-256 of AMD-NR-bridge-0.4.0.zip: `1F32…`") — the first 64-hex token after the asset
    /// name. Null when the notes don't mention that asset, rather than guessing at an unrelated
    /// hash.</summary>
    public static string? ExtractSha256FromBody(string? body, string assetName)
    {
        if (string.IsNullOrEmpty(body)) return null;
        var idx = body.IndexOf(assetName, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return null;
        var match = Regex.Match(body.Substring(idx + assetName.Length), @"\b[0-9A-Fa-f]{64}\b");
        return match.Success ? match.Value.ToLowerInvariant() : null;
    }

    public Task<string?> ResolveChecksumAsync(
        DlssNrOnAmdRelease release,
        Func<string, int, int, Task<HttpResponseMessage>> getAsync,
        IDiagnosticSink log) => Task.FromResult<string?>(null); // published in the release notes

    public async Task<string> FinishDownloadAsync(string downloadedPath, string destDir, DlssNrOnAmdRelease release)
    {
        if (Directory.Exists(destDir)) Directory.Delete(destDir, recursive: true);
        await Task.Run(() => ReleaseArchiveExtractor.ExtractZip(downloadedPath, destDir));

        var asiPath = Path.Combine(destDir, BridgeAsiFileName);
        if (!File.Exists(asiPath))
            throw new InvalidOperationException(
                $"{release.AssetName} does not contain {BridgeAsiFileName} — unsupported release layout.");
        return asiPath;
    }

    public void CleanupFailedDownload(string destDir)
    {
        try { if (Directory.Exists(destDir)) Directory.Delete(destDir, recursive: true); }
        catch { /* best effort */ }
    }
}
