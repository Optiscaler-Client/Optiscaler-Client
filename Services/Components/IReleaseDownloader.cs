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
using System.Threading.Tasks;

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
