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
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using OptiscalerClient.Helpers;

namespace OptiscalerClient.Services.DlssNr;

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

        string? exeUrl = null, exeName = null;
        foreach (var (name, assetUrl) in GitHubReleaseParser.GetAssets(releaseElement))
        {
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                exeUrl = assetUrl;
                exeName = name;
                break;
            }
        }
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
                using var resp = await getAsync(apiUrl, 2, 15);
                if (!resp.IsSuccessStatusCode) continue;

                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
                foreach (var (name, assetUrl) in GitHubReleaseParser.GetAssets(doc.RootElement))
                {
                    var isChecksumsFile =
                        name.Contains("sha256", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "checksums.txt", StringComparison.OrdinalIgnoreCase);
                    if (!isChecksumsFile ||
                        !(name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) || !name.Contains('.')))
                        continue;

                    using var checksumResp = await getAsync(assetUrl, 1, 15);
                    if (!checksumResp.IsSuccessStatusCode) continue;
                    var sha256 = ChecksumFileParser.FindSha256(
                        await checksumResp.Content.ReadAsStringAsync(), release.AssetName);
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
    {
        var destPath = Path.Combine(destDir, CacheFileName);
        File.Move(downloadedPath, destPath, overwrite: true);
        return Task.FromResult(destPath);
    }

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

        string? tarUrl = null;
        foreach (var (name, assetUrl) in GitHubReleaseParser.GetAssets(releaseElement))
        {
            if (!string.Equals(name, AssetName, StringComparison.OrdinalIgnoreCase)) continue;
            tarUrl = assetUrl;
            break;
        }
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
            using var resp = await getAsync(apiUrl, 2, 15);
            if (!resp.IsSuccessStatusCode) return null;

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            foreach (var (name, assetUrl) in GitHubReleaseParser.GetAssets(doc.RootElement))
            {
                if (!string.Equals(name, AssetName + ".sha256", StringComparison.OrdinalIgnoreCase))
                    continue;

                using var sumResp = await getAsync(assetUrl, 1, 15);
                if (!sumResp.IsSuccessStatusCode) continue;
                var text = await sumResp.Content.ReadAsStringAsync();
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
    {
        var destPath = Path.Combine(destDir, CacheFileName);
        File.Move(downloadedPath, destPath, overwrite: true);
        return Task.FromResult(destPath);
    }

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

        string? zipUrl = null, zipName = null;
        foreach (var (name, assetUrl) in GitHubReleaseParser.GetAssets(releaseElement))
        {
            if (name.StartsWith(AssetPrefix, StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                zipUrl = assetUrl;
                zipName = name;
                break;
            }
        }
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
