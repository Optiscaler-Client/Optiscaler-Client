// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Services.Components;

/// <summary>One download: the bytes, the release metadata that may contain a published checksum,
/// and the transport settings. Every component download uses this single path.</summary>
public sealed class DownloadRequest
{
    public DownloadRequest(string url, string destinationPath, string label)
    {
        Url = url;
        DestinationPath = destinationPath;
        Label = label;
    }

    public string Url { get; }
    public string DestinationPath { get; }
    public string Label { get; }
    public string? ReleaseJson { get; init; }
    public IProgress<double>? Progress { get; init; }
    public long EstimatedBytes { get; init; } = 20 * 1024 * 1024;
    public int MaxRetries { get; init; } = 3;
    public int TimeoutSeconds { get; init; } = 120;

    /// <summary>
    /// Opt-out for the rare plain-file source that publishes no checksum at all (for example the
    /// RenoDX wiki snapshot). Every GitHub release asset must leave this false so verification
    /// fails closed.
    /// </summary>
    public bool AllowUnverified { get; init; }
}

/// <summary>Streams and verifies downloads. Verification fails closed: a mismatch or missing
/// checksum deletes the download and throws; only an explicit AllowUnverified request skips it.</summary>
public interface IReleaseDownloader
{
    Task DownloadAsync(DownloadRequest request);

    /// <summary>Verifies an already downloaded file, used by cached-artifact paths too.</summary>
    Task VerifyAsync(string filePath, string? releaseJson, string downloadUrl, string label);

    /// <summary>Legacy streaming seam kept for direct call sites outside the component facade.</summary>
    Task StreamToFileAsync(
        Func<System.Net.Http.HttpClient> getClient, string url, string destPath,
        IProgress<double>? progress = null, long estimatedBytes = 20 * 1024 * 1024,
        int maxRetries = 3, int timeoutSeconds = 120,
        System.Threading.CancellationToken cancellationToken = default);

    bool IsDownloadActive(string version);

    /// <summary>Marks a version in-flight until the returned lease is disposed.</summary>
    IDisposable TrackDownload(string version);
}
