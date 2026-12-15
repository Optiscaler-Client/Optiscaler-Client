// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace OptiscalerClient.Helpers;

public enum IntegrityFailure
{
    None,
    SizeMismatch,
    HashMismatch,
    ReadError
}

public readonly record struct IntegrityCheckResult(
    IntegrityFailure Failure,
    long ActualSize,
    string? ErrorMessage = null)
{
    public bool IsValid => Failure == IntegrityFailure.None;
}

/// <summary>Pinned size/SHA-256 metadata published for a single release asset.</summary>
public readonly record struct PublishedChecksum(long? Size, string? Sha256)
{
    public bool HasChecksum => !string.IsNullOrEmpty(Sha256);
}

/// <summary>A checksum sidecar published next to a release asset: the sidecar URL plus the
/// asset name its hash must be looked up under.</summary>
public readonly record struct ChecksumSidecar(string AssetName, string Url);

/// <summary>
/// Pinned size/SHA-256 verification shared by downloads and cached artifacts. Kept BCL-only so
/// the security gate can be tested on every platform (including Linux, where Authenticode checks
/// don't apply). Callers remain responsible for deleting a rejected file.
/// </summary>
public static class DownloadIntegrity
{
    public static string ComputeSha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    public static IntegrityCheckResult VerifySizeAndHash(string path, long expectedSize, string expectedHash)
    {
        try
        {
            var length = new FileInfo(path).Length;
            if (length != expectedSize)
                return new(IntegrityFailure.SizeMismatch, length);

            return VerifyHashCore(path, expectedHash, length);
        }
        catch (Exception ex)
        {
            return new(IntegrityFailure.ReadError, 0, ex.Message);
        }
    }

    /// <summary>Hash-only variant for releases that publish a SHA-256 but no size (for example a
    /// standalone ".sha256" sidecar). Uses the exact same hash implementation as
    /// <see cref="VerifySizeAndHash"/>.</summary>
    public static IntegrityCheckResult VerifyHash(string path, string expectedHash)
    {
        try
        {
            return VerifyHashCore(path, expectedHash, new FileInfo(path).Length);
        }
        catch (Exception ex)
        {
            return new(IntegrityFailure.ReadError, 0, ex.Message);
        }
    }

    private static IntegrityCheckResult VerifyHashCore(string path, string expectedHash, long length)
    {
        var hash = ComputeSha256(path);
        return string.Equals(hash, expectedHash, StringComparison.OrdinalIgnoreCase)
            ? new IntegrityCheckResult(IntegrityFailure.None, length)
            : new IntegrityCheckResult(IntegrityFailure.HashMismatch, length);
    }

    /// <summary>
    /// Reads the size and GitHub's "digest" field ("sha256:&lt;hex&gt;") for the asset matching
    /// <paramref name="downloadUrl"/> from a releases API response (an object for a single tag or
    /// an array for a release list). Pure/BCL-only so the lookup is unit-testable; no checksum is
    /// invented when the publisher did not provide one.
    /// </summary>
    public static PublishedChecksum FindPublishedChecksum(string? releaseJson, string downloadUrl)
    {
        if (string.IsNullOrWhiteSpace(releaseJson) || string.IsNullOrWhiteSpace(downloadUrl))
            return default;

        try
        {
            using var doc = JsonDocument.Parse(releaseJson);
            foreach (var release in EnumerateReleases(doc.RootElement))
            {
                if (!release.TryGetProperty("assets", out var assets)) continue;
                foreach (var asset in assets.EnumerateArray())
                {
                    if (!asset.TryGetProperty("browser_download_url", out var urlProp)) continue;
                    var assetUrl = urlProp.GetString();
                    if (!string.Equals(assetUrl, downloadUrl, StringComparison.OrdinalIgnoreCase))
                        continue;

                    long? size = asset.TryGetProperty("size", out var sizeProp) &&
                                 sizeProp.ValueKind == JsonValueKind.Number &&
                                 sizeProp.TryGetInt64(out var parsedSize)
                        ? parsedSize
                        : null;

                    string? hash = null;
                    if (asset.TryGetProperty("digest", out var digestProp))
                    {
                        var digest = digestProp.GetString();
                        const string sha256Prefix = "sha256:";
                        if (!string.IsNullOrEmpty(digest) &&
                            digest.StartsWith(sha256Prefix, StringComparison.OrdinalIgnoreCase))
                            hash = digest[sha256Prefix.Length..];
                    }

                    return new PublishedChecksum(size, hash);
                }
            }
        }
        catch (JsonException)
        {
            // A malformed response must not be treated as a valid checksum source.
        }
        return default;
    }

    /// <summary>Finds a published checksum sidecar ("&lt;asset&gt;.sha256" or SHA256SUMS-style)
    /// belonging to the asset matching <paramref name="downloadUrl"/>. The caller fetches the
    /// sidecar and parses it with <see cref="ChecksumFileParser"/>.</summary>
    public static ChecksumSidecar? FindChecksumSidecar(string? releaseJson, string downloadUrl)
    {
        if (string.IsNullOrWhiteSpace(releaseJson) || string.IsNullOrWhiteSpace(downloadUrl))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(releaseJson);
            foreach (var release in EnumerateReleases(doc.RootElement))
            {
                if (!release.TryGetProperty("assets", out var assets)) continue;

                string? assetName = null;
                foreach (var asset in assets.EnumerateArray())
                {
                    if (!asset.TryGetProperty("browser_download_url", out var urlProp)) continue;
                    if (!string.Equals(urlProp.GetString(), downloadUrl, StringComparison.OrdinalIgnoreCase))
                        continue;
                    assetName = asset.TryGetProperty("name", out var nameProp) ? nameProp.GetString() : null;
                    break;
                }
                if (string.IsNullOrEmpty(assetName)) continue;

                foreach (var asset in assets.EnumerateArray())
                {
                    if (!asset.TryGetProperty("name", out var nameProp) ||
                        !asset.TryGetProperty("browser_download_url", out var urlProp))
                        continue;
                    var name = nameProp.GetString() ?? "";
                    var url = urlProp.GetString();
                    if (string.IsNullOrEmpty(url)) continue;

                    var isDedicated = string.Equals(name, assetName + ".sha256", StringComparison.OrdinalIgnoreCase) ||
                                      string.Equals(name, assetName + ".sha256.txt", StringComparison.OrdinalIgnoreCase);
                    var isGeneric = string.Equals(name, "SHA256SUMS", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(name, "SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase) ||
                                    string.Equals(name, "checksums.txt", StringComparison.OrdinalIgnoreCase);
                    if (isDedicated || isGeneric)
                        return new ChecksumSidecar(assetName, url);
                }
            }
        }
        catch (JsonException)
        {
            // Malformed metadata yields no sidecar, never a fabricated checksum.
        }
        return null;
    }

    private static System.Collections.Generic.IEnumerable<JsonElement> EnumerateReleases(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Object)
        {
            yield return root;
        }
        else if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var element in root.EnumerateArray())
                yield return element;
        }
    }
}
