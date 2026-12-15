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
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services
{
    /// <summary>
    /// Centralized HTTP client factory that respects proxy configuration.
    /// All services should obtain their HttpClient from here so that proxy
    /// settings are applied consistently across the application.
    /// </summary>
    public static class NetworkService
    {
        private static readonly object _lock = new();
        private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);
        private const string DefaultUserAgent = "OptiscalerClient/1.0";
        private static readonly INetworkClientFactory _clientFactory = new NetworkClientFactory();

        private static volatile HttpClient _httpClient = CreateConfiguredClient(null, DefaultTimeout, DefaultUserAgent);
        private static NetworkConfig? _currentConfig;
        private static IDiagnosticSink _diagnostics = NullDiagnosticSink.Instance;

        /// <summary>Singleton adapter that lets injectable services create proxy-aware clients.</summary>
        public static INetworkClientFactory ClientFactory => _clientFactory;

        /// <summary>Wired by AppServices at startup so network errors reach the debug window.</summary>
        public static void SetDiagnosticSink(IDiagnosticSink sink)
        {
            lock (_lock)
            {
                _diagnostics = sink ?? NullDiagnosticSink.Instance;
            }
        }

        /// <summary>Returns the shared <see cref="HttpClient"/> configured with the current proxy settings.</summary>
        public static HttpClient GetHttpClient()
        {
            lock (_lock)
            {
                return _httpClient;
            }
        }

        /// <summary>
        /// Creates a dedicated proxy-aware client for a service with different transport needs.
        /// The caller's timeout and User-Agent are applied to that client instead of the shared
        /// defaults (cover lookups, for example, use 10s rather than 30s).
        /// </summary>
        public static HttpClient CreateClient(TimeSpan timeout, string userAgent)
        {
            lock (_lock)
            {
                return CreateConfiguredClient(_currentConfig, timeout, userAgent);
            }
        }

        /// <summary>
        /// Reconfigures the shared <see cref="HttpClient"/> with the provided <paramref name="config"/>.
        /// Repeated calls with identical settings are no-ops (services read config in many places).
        /// The replaced client is disposed on a delay so in-flight requests — including long
        /// streamed downloads — can finish against the old proxy instead of being aborted.
        /// </summary>
        public static void Configure(NetworkConfig config)
        {
            lock (_lock)
            {
                if (_currentConfig != null && IsSameConfig(_currentConfig, config))
                    return;

                var previousClient = _httpClient;
                _httpClient = CreateConfiguredClient(config, DefaultTimeout, DefaultUserAgent);
                RetireClient(previousClient);
                _currentConfig = new NetworkConfig
                {
                    UseSystemProxy = config.UseSystemProxy,
                    ProxyType = config.ProxyType,
                    ProxyHost = config.ProxyHost,
                    ProxyPort = config.ProxyPort,
                    ProxyRequiresAuth = config.ProxyRequiresAuth,
                    ProxyUsername = config.ProxyUsername,
                    ProxyPassword = config.ProxyPassword
                };
            }
        }

        /// <summary>
        /// HttpClient.Timeout is 30s for headers, but downloads use ResponseHeadersRead and can
        /// stream much longer. Ten minutes is enough of a grace period to avoid disposing a client
        /// that still has an active download, while still releasing its handler and connection pool.
        /// </summary>
        private static void RetireClient(HttpClient client) => _ = DisposeAfterDelayAsync(client);

        private static async Task DisposeAfterDelayAsync(HttpClient client)
        {
            await Task.Delay(TimeSpan.FromMinutes(10)).ConfigureAwait(false);
            try { client.Dispose(); } catch { }
        }

        private static bool IsSameConfig(NetworkConfig a, NetworkConfig b) =>
            a.UseSystemProxy == b.UseSystemProxy &&
            a.ProxyPort == b.ProxyPort &&
            a.ProxyRequiresAuth == b.ProxyRequiresAuth &&
            string.Equals(a.ProxyType, b.ProxyType, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(a.ProxyHost, b.ProxyHost, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(a.ProxyUsername, b.ProxyUsername, StringComparison.Ordinal) &&
            string.Equals(a.ProxyPassword, b.ProxyPassword, StringComparison.Ordinal);

        private static HttpClient CreateConfiguredClient(NetworkConfig? config, TimeSpan timeout, string userAgent)
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };

            if (config != null
                && !config.UseSystemProxy
                && !string.IsNullOrWhiteSpace(config.ProxyHost)
                && config.ProxyPort.HasValue)
            {
                var scheme = string.Equals(config.ProxyType, "SOCKS5", StringComparison.OrdinalIgnoreCase)
                    ? "socks5"
                    : "http";
                try
                {
                    var proxyUri = new Uri($"{scheme}://{config.ProxyHost}:{config.ProxyPort}");
                    var proxy = new WebProxy(proxyUri);
                    if (config.ProxyRequiresAuth && !string.IsNullOrEmpty(config.ProxyUsername))
                    {
                        proxy.Credentials = new NetworkCredential(
                            config.ProxyUsername,
                            config.ProxyPassword ?? string.Empty);
                    }
                    handler.Proxy = proxy;
                    handler.UseProxy = true;
                }
                catch (Exception ex)
                {
                    // Invalid proxy settings — tell the user via the diagnostic log instead of
                    // silently ignoring a setting they explicitly configured.
                    _diagnostics.Log($"[Network] Invalid proxy configuration ({scheme}://{config.ProxyHost}:{config.ProxyPort}): {ex.Message}. Falling back to system proxy.");
                    handler.UseProxy = true;
                }
            }
            else
            {
                // Honor system proxy or HTTP_PROXY / HTTPS_PROXY env vars.
                handler.UseProxy = true;
            }

            var client = new HttpClient(handler, disposeHandler: true);
            client.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
            client.Timeout = timeout;
            return client;
        }
    }

    /// <summary>Production implementation of the network seam; a single shared instance.</summary>
    internal sealed class NetworkClientFactory : INetworkClientFactory
    {
        public HttpClient CreateClient(TimeSpan timeout, string userAgent) =>
            NetworkService.CreateClient(timeout, userAgent);
    }
}
