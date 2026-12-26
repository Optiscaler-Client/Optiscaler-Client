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
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using OptiscalerClient.Services;
using OptiscalerClient.Views;

namespace OptiscalerClient.Helpers
{
    /// <summary>
    /// Shared HTTP GET-with-retry helper. Extracted from ComponentManagementService so any
    /// service hitting a remote host (GitHub API, raw.githubusercontent.com, etc.) reuses the
    /// same exponential-backoff/timeout behavior instead of duplicating it.
    /// </summary>
    public static class HttpRetryHelper
    {
        /// <summary>Rejects non-HTTPS and relative URLs before any request leaves the process.</summary>
        internal static void EnsureHttpsUrl(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    $"Refusing to request non-HTTPS URL '{url}'.");
        }

        /// <summary>
        /// Executes an HTTP GET with per-attempt timeout and exponential-backoff retries on
        /// transient network errors. Does NOT retry on HTTP error status codes (e.g. 404).
        /// A 403 is treated as a GitHub REST API rate limit (throws <see cref="GitHubRateLimitException"/>
        /// immediately, no retry) — only correct for api.github.com; callers hitting other hosts
        /// (e.g. raw.githubusercontent.com) should check the status code themselves instead.
        /// </summary>
        public static async Task<HttpResponseMessage> GetWithRetryAsync(
            Func<HttpClient> getClient, string url,
            int maxRetries = 3, int timeoutSeconds = 30,
            CancellationToken cancellationToken = default)
        {
            EnsureHttpsUrl(url);
            int[] backoff = { 1000, 3000, 7000 };
            Exception? lastEx = null;
            for (int attempt = 0; attempt <= maxRetries; attempt++)
            {
                // A caller that has already cancelled must not reach the network at all. The
                // linked CTS below only signals cancellation to an in-flight request; a stub or
                // a handler that ignores its token would otherwise complete successfully.
                cancellationToken.ThrowIfCancellationRequested();
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
                try
                {
                    var resp = await getClient().GetAsync(url, cts.Token);
                    if ((int)resp.StatusCode == 403)
                    {
                        resp.Dispose();
                        throw new GitHubRateLimitException();
                    }
                    return resp;
                }
                catch (GitHubRateLimitException)
                {
                    throw; // propagate immediately, no retry
                }
                catch (Exception ex) when (ex is HttpRequestException
                    || ex is ObjectDisposedException  // HttpClient replaced mid-flight; retry picks up the new client
                    || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
                {
                    lastEx = ex is OperationCanceledException
                        ? new TimeoutException($"Request timed out after {timeoutSeconds}s (attempt {attempt + 1})")
                        : ex;
                    DebugWindow.Log($"[HTTP] Attempt {attempt + 1}/{maxRetries + 1} failed for {url}: {lastEx.Message}");
                }
                if (attempt < maxRetries)
                    await Task.Delay(backoff[Math.Min(attempt, backoff.Length - 1)], cancellationToken);
            }
            throw lastEx!;
        }

        /// <summary>
        /// Streams a GET response to <paramref name="destPath"/> with the same retry/backoff rules as
        /// <see cref="GetWithRetryNoRateLimitAsync"/>. The bytes land in a sibling ".part" file first and
        /// are moved into place only after the full response was read, so a failed/cancelled download
        /// never leaves a truncated file that a later "is it cached?" check would accept as valid.
        /// </summary>
        public static async Task DownloadToFileAsync(
            Func<HttpClient> getClient, string url, string destPath,
            IProgress<double>? progress = null, long estimatedBytes = 20 * 1024 * 1024,
            int maxRetries = 3, int timeoutSeconds = 120,
            CancellationToken cancellationToken = default)
        {
            // A caller that has already cancelled must not reach the network at all.
            cancellationToken.ThrowIfCancellationRequested();
            EnsureHttpsUrl(url);

            var tempPath = destPath + ".part";
            var parentDir = Path.GetDirectoryName(Path.GetFullPath(destPath));
            if (!string.IsNullOrEmpty(parentDir))
                Directory.CreateDirectory(parentDir);

            Exception? lastEx = null;
            try
            {
                int[] backoff = { 2000, 5000, 10000 };
                for (int attempt = 0; attempt <= maxRetries; attempt++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
                    try
                    {
                        if (File.Exists(tempPath))
                            File.Delete(tempPath);

                        using var response = await getClient().GetAsync(
                            url, HttpCompletionOption.ResponseHeadersRead, cts.Token);
                        response.EnsureSuccessStatusCode();
                        // Re-check after redirects so a downgrade to plain HTTP is rejected.
                        EnsureHttpsUrl(response.RequestMessage?.RequestUri?.ToString() ?? url);

                        var totalBytes = response.Content.Headers.ContentLength ?? estimatedBytes;
                        long totalRead = 0;
                        using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write,
                                   FileShare.None, 65536))
                        using (var stream = await response.Content.ReadAsStreamAsync(cts.Token))
                        {
                            var buffer = new byte[65536];
                            int read;
                            while ((read = await stream.ReadAsync(buffer.AsMemory(), cts.Token)) > 0)
                            {
                                await fs.WriteAsync(buffer.AsMemory(0, read), cts.Token);
                                totalRead += read;
                                progress?.Report((double)totalRead / totalBytes * 100.0);
                            }
                        }

                        // Only a completely written file is ever published under the cache name.
                        File.Move(tempPath, destPath, overwrite: true);
                        progress?.Report(100.0);
                        return;
                    }
                    catch (Exception ex) when (ex is HttpRequestException
                        || ex is ObjectDisposedException
                        || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
                    {
                        lastEx = ex is OperationCanceledException
                            ? new TimeoutException($"Download timed out after {timeoutSeconds}s (attempt {attempt + 1})")
                            : ex;
                        DebugWindow.Log($"[Download] Attempt {attempt + 1}/{maxRetries + 1} failed for {Path.GetFileName(url)}: {lastEx.Message}");
                        TryDeletePartial(tempPath);
                    }
                    if (attempt < maxRetries)
                        await Task.Delay(backoff[Math.Min(attempt, backoff.Length - 1)], cancellationToken);
                }
                throw lastEx!;
            }
            finally
            {
                TryDeletePartial(tempPath);
            }
        }

        private static void TryDeletePartial(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        /// <summary>
        /// Same retry/backoff behavior as <see cref="GetWithRetryAsync"/> but without the
        /// api.github.com-specific 403-as-rate-limit assumption — any non-success status code is
        /// simply returned to the caller to inspect. Use this for hosts other than api.github.com
        /// (e.g. raw.githubusercontent.com), where a 403 doesn't necessarily mean rate limiting.
        /// </summary>
        public static async Task<HttpResponseMessage> GetWithRetryNoRateLimitAsync(
            Func<HttpClient> getClient, string url,
            int maxRetries = 3, int timeoutSeconds = 30,
            CancellationToken cancellationToken = default)
        {
            EnsureHttpsUrl(url);
            int[] backoff = { 1000, 3000, 7000 };
            Exception? lastEx = null;
            for (int attempt = 0; attempt <= maxRetries; attempt++)
            {
                // A caller that has already cancelled must not reach the network at all. The
                // linked CTS below only signals cancellation to an in-flight request; a stub or
                // a handler that ignores its token would otherwise complete successfully.
                cancellationToken.ThrowIfCancellationRequested();
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));
                try
                {
                    return await getClient().GetAsync(url, cts.Token);
                }
                catch (Exception ex) when (ex is HttpRequestException
                    || ex is ObjectDisposedException
                    || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
                {
                    lastEx = ex is OperationCanceledException
                        ? new TimeoutException($"Request timed out after {timeoutSeconds}s (attempt {attempt + 1})")
                        : ex;
                    DebugWindow.Log($"[HTTP] Attempt {attempt + 1}/{maxRetries + 1} failed for {url}: {lastEx.Message}");
                }
                if (attempt < maxRetries)
                    await Task.Delay(backoff[Math.Min(attempt, backoff.Length - 1)], cancellationToken);
            }
            throw lastEx!;
        }
    }
}
