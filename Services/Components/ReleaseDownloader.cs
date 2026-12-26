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
using System.Threading;
using System.Threading.Tasks;
using OptiscalerClient.Helpers;
using static OptiscalerClient.Helpers.HttpRetryHelper;

namespace OptiscalerClient.Services.Components;

/// <summary>
/// The one download path for every component. Streaming, retry, published-checksum verification
/// and the OptiScaler in-flight lease all live here; the facade only decides which URL to fetch.
/// </summary>
public sealed class ReleaseDownloader : IReleaseDownloader
{
    private readonly Func<HttpClient> _getClient;
    private readonly INetworkClientFactory _networkClients;
    private readonly IDiagnosticSink _diagnostics;
    private readonly ComponentState _state;

    public ReleaseDownloader(
        Func<HttpClient>? getClient = null,
        INetworkClientFactory? networkClients = null,
        IDiagnosticSink? diagnostics = null,
        ComponentState? state = null)
    {
        _getClient = getClient ?? NetworkService.GetHttpClient;
        _networkClients = networkClients ?? AppServices.NetworkClientFactory;
        _diagnostics = diagnostics ?? AppServices.Diagnostics;
        _state = state ?? ComponentState.Resolve();
    }

    internal ReleaseDownloader(ComponentServiceDependencies dependencies, ComponentState? state = null)
        : this(dependencies.GetClient, dependencies.NetworkClients, dependencies.Diagnostics, state)
    {
    }

    public Task StreamToFileAsync(
        Func<HttpClient> getClient, string url, string destPath,
        IProgress<double>? progress = null, long estimatedBytes = 20 * 1024 * 1024,
        int maxRetries = 3, int timeoutSeconds = 120,
        CancellationToken cancellationToken = default)
        => StreamToFileAsyncStatic(
            getClient, url, destPath, progress, estimatedBytes, maxRetries, timeoutSeconds,
            cancellationToken);

    internal static Task StreamToFileAsyncStatic(
        Func<HttpClient> getClient, string url, string destPath,
        IProgress<double>? progress, long estimatedBytes, int maxRetries, int timeoutSeconds,
        CancellationToken cancellationToken)
        => HttpRetryHelper.DownloadToFileAsync(
            getClient, url, destPath, progress, estimatedBytes, maxRetries, timeoutSeconds,
            cancellationToken);

    public async Task DownloadAsync(DownloadRequest request)
    {
        await StreamToFileAsync(
            _getClient, request.Url, request.DestinationPath,
            request.Progress, request.EstimatedBytes, request.MaxRetries, request.TimeoutSeconds);

        if (request.AllowUnverified)
        {
            _diagnostics.Log($"[{request.Label}] No checksum available for {Path.GetFileName(request.Url)} — allowed by request.");
            return;
        }
        await VerifyAsync(request.DestinationPath, request.ReleaseJson, request.Url, request.Label);
    }

    /// <summary>
    /// Verifies against checksum metadata published with the release. Fails closed when no
    /// checksum can be resolved or the published checksum does not match; rejected files are deleted.
    /// </summary>
    public async Task VerifyAsync(
        string filePath, string? releaseJson, string downloadUrl, string label)
    {
        var pinned = DownloadIntegrity.FindPublishedChecksum(releaseJson, downloadUrl);
        var hash = pinned.Sha256;
        var size = pinned.Size;

        if (string.IsNullOrEmpty(hash))
        {
            var sidecar = DownloadIntegrity.FindChecksumSidecar(releaseJson, downloadUrl);
            if (sidecar != null)
            {
                try
                {
                    using var client = _networkClients.CreateClient(
                        TimeSpan.FromSeconds(15), "OptiscalerClient/1.0");
                    using var resp = await GetWithRetryNoRateLimitAsync(() => client, sidecar.Value.Url,
                        maxRetries: 1, timeoutSeconds: 15);
                    if (resp.IsSuccessStatusCode)
                    {
                        var text = await resp.Content.ReadAsStringAsync();
                        hash = ChecksumFileParser.FindSha256(text, sidecar.Value.AssetName);
                        if (string.IsNullOrEmpty(hash))
                        {
                            // A dedicated "<asset>.sha256" sidecar can be a bare hash with no
                            // filename at all; accept only a single well-formed SHA-256 token.
                            var tokens = text.Trim().Split(
                                [' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
                            if (tokens.Length == 1 && tokens[0].Length == 64 && tokens[0].All(Uri.IsHexDigit))
                                hash = tokens[0];
                        }
                    }
                }
                catch (Exception ex)
                {
                    _diagnostics.Log($"[{label}] Checksum sidecar lookup failed: {ex.Message}");
                }
            }
        }

        var fileName = Path.GetFileName(downloadUrl);
        if (string.IsNullOrEmpty(hash))
        {
            try { if (File.Exists(filePath)) File.Delete(filePath); } catch { /* best effort */ }
            _diagnostics.Log($"[{label}] No published checksum for {fileName} — rejecting unverified download.");
            throw new InvalidOperationException(
                $"No published SHA-256 checksum is available for {fileName}; refusing to use an unverified download.");
        }

        var result = size.HasValue
            ? DownloadIntegrity.VerifySizeAndHash(filePath, size.Value, hash)
            : DownloadIntegrity.VerifyHash(filePath, hash);
        if (!result.IsValid)
        {
            try { if (File.Exists(filePath)) File.Delete(filePath); } catch { /* best effort */ }
            var reason = result.Failure switch
            {
                IntegrityFailure.SizeMismatch => $"size is {result.ActualSize} bytes, expected {size!.Value}",
                IntegrityFailure.HashMismatch => $"SHA-256 mismatch (expected {hash})",
                _ => $"could not be checked ({result.ErrorMessage})"
            };
            throw new InvalidOperationException(
                $"Downloaded file {fileName} failed integrity verification: {reason}. Discarded.");
        }

        _diagnostics.Log($"[{label}] Checksum verified{(size.HasValue ? " (size + SHA-256)" : " (SHA-256)")} for {fileName}");
    }

    public bool IsDownloadActive(string version) => IsDownloadActiveCore(_state, version);

    /// <summary>Legacy static lease check forwarded to the shared runtime state.</summary>
    public static bool IsDownloadActiveStatic(string version)
        => IsDownloadActiveCore(ComponentState.Resolve(), version);

    private static bool IsDownloadActiveCore(ComponentState state, string version)
    {
        if (string.IsNullOrWhiteSpace(version)) return false;
        lock (state._downloadLock)
            return state._activeOptiDownloads.Contains(version);
    }

    public IDisposable TrackDownload(string version)
    {
        lock (_state._downloadLock)
        {
            if (_state._activeOptiDownloads.Contains(version))
                throw new VersionUnavailableException(version, "Download already in progress for this version.");
            _state._activeOptiDownloads.Add(version);
        }
        return new DownloadLease(_state, version);
    }

    private sealed class DownloadLease : IDisposable
    {
        private readonly ComponentState _state;
        private readonly string _version;
        private bool _released;

        internal DownloadLease(ComponentState state, string version)
        {
            _state = state;
            _version = version;
        }

        public void Dispose()
        {
            if (_released) return;
            _released = true;
            lock (_state._downloadLock)
                _state._activeOptiDownloads.Remove(_version);
        }
    }
}
