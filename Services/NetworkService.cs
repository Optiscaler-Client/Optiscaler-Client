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
using System.Net;
using System.Net.Http;
using System.Threading;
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

        // The shared HttpClient is a stable facade over a routing handler. Reconfiguring swaps the
        // inner handler behind the router and retires the old one through a reference count: an
        // in-flight request keeps its old handler alive until its response is disposed, and once
        // the count reaches zero the retired handler is disposed immediately instead of lingering
        // for ten minutes. Because the swap and request acquisition happen under the router lock,
        // a caller can never observe a retired-disposed handler.
        private static readonly RoutingHandler _routingHandler = new(CreateHandler(null));
        private static readonly HttpClient _httpClient = CreateSharedClient(_routingHandler);
        private static NetworkConfig? _currentConfig;
        private static IDiagnosticSink _diagnostics = NullDiagnosticSink.Instance;

        /// <summary>Test seam: replaces the real socket handler so dispose/ref-count behavior is observable.</summary>
        internal static Func<NetworkConfig?, HttpMessageHandler>? HandlerFactoryOverride { get; set; }

        /// <summary>Singleton adapter that lets injectable services create proxy-aware clients.</summary>
        public static INetworkClientFactory ClientFactory => _clientFactory;

        /// <summary>Restores the shared client to a fresh real handler after a test uses the seam.</summary>
        internal static void ResetForTests()
        {
            HandlerFactoryOverride = null;
            lock (_lock)
            {
                _routingHandler.Replace(CreateConfiguredHandler(null));
                _currentConfig = null;
            }
        }

        private static HttpClient CreateSharedClient(RoutingHandler routingHandler)
        {
            var client = new HttpClient(routingHandler, disposeHandler: true)
            {
                Timeout = DefaultTimeout
            };
            client.DefaultRequestHeaders.UserAgent.ParseAdd(DefaultUserAgent);
            return client;
        }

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
        /// The old handler is retired and disposed as soon as no in-flight request still uses it,
        /// so long streamed downloads finish against the old proxy without leaking connections.
        /// </summary>
        public static void Configure(NetworkConfig config)
        {
            lock (_lock)
            {
                if (_currentConfig != null && IsSameConfig(_currentConfig, config))
                    return;

                _routingHandler.Replace(CreateHandler(config));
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

        private static bool IsSameConfig(NetworkConfig a, NetworkConfig b) =>
            a.UseSystemProxy == b.UseSystemProxy &&
            a.ProxyPort == b.ProxyPort &&
            a.ProxyRequiresAuth == b.ProxyRequiresAuth &&
            string.Equals(a.ProxyType, b.ProxyType, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(a.ProxyHost, b.ProxyHost, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(a.ProxyUsername, b.ProxyUsername, StringComparison.Ordinal) &&
            string.Equals(a.ProxyPassword, b.ProxyPassword, StringComparison.Ordinal);

        private static HttpMessageHandler CreateHandler(NetworkConfig? config) =>
            HandlerFactoryOverride?.Invoke(config) ?? CreateConfiguredHandler(config);

        private static HttpMessageHandler CreateConfiguredHandler(NetworkConfig? config)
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

            return handler;
        }

        private static HttpClient CreateConfiguredClient(NetworkConfig? config, TimeSpan timeout, string userAgent)
        {
            var client = new HttpClient(CreateHandler(config), disposeHandler: true);
            client.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
            client.Timeout = timeout;
            return client;
        }

        private sealed class RoutingHandler : HttpMessageHandler
        {
            private readonly object _gate = new();
            private EndpointLease? _current;
            private bool _disposed;

            public RoutingHandler(HttpMessageHandler initial)
            {
                _current = new EndpointLease(initial);
            }

            public void Replace(HttpMessageHandler next)
            {
                EndpointLease? previous;
                lock (_gate)
                {
                    if (_disposed)
                    {
                        previous = null;
                        next.Dispose();
                    }
                    else
                    {
                        previous = _current;
                        _current = new EndpointLease(next);
                    }
                }
                previous?.Retire();
            }

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                EndpointLease lease;
                lock (_gate)
                {
                    if (_disposed || _current is null)
                        throw new ObjectDisposedException(nameof(RoutingHandler));
                    lease = _current;
                    lease.Acquire();
                }
                return lease.SendAsync(request, cancellationToken);
            }

            protected override void Dispose(bool disposing)
            {
                EndpointLease? previous = null;
                if (disposing)
                {
                    lock (_gate)
                    {
                        if (!_disposed)
                        {
                            _disposed = true;
                            previous = _current;
                            _current = null;
                        }
                    }
                }
                previous?.Retire();
                base.Dispose(disposing);
            }
        }

        private sealed class EndpointLease
        {
            private readonly object _gate = new();
            private readonly HttpMessageInvoker _invoker;
            private int _activeRequests;
            private bool _retired;
            private bool _disposed;

            public EndpointLease(HttpMessageHandler handler)
            {
                _invoker = new HttpMessageInvoker(handler, disposeHandler: true);
            }

            public void Acquire()
            {
                lock (_gate)
                {
                    if (_disposed)
                        throw new ObjectDisposedException(nameof(HttpMessageHandler));
                    _activeRequests++;
                }
            }

            public async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                var releaseOnExit = true;
                try
                {
                    var response = await _invoker.SendAsync(request, cancellationToken).ConfigureAwait(false);
                    if (response.Content is { } content)
                    {
                        // Keep the lease alive while ResponseHeadersRead content is still streaming;
                        // disposing the response/content releases the retired handler.
                        response.Content = new LeaseHttpContent(content, Release);
                        releaseOnExit = false;
                    }
                    return response;
                }
                finally
                {
                    if (releaseOnExit)
                        Release();
                }
            }

            public void Retire()
            {
                var dispose = false;
                lock (_gate)
                {
                    if (_retired)
                        return;
                    _retired = true;
                    if (_activeRequests == 0 && !_disposed)
                    {
                        _disposed = true;
                        dispose = true;
                    }
                }
                if (dispose)
                    DisposeHandler();
            }

            private void Release()
            {
                var dispose = false;
                lock (_gate)
                {
                    if (_activeRequests <= 0)
                        return;
                    _activeRequests--;
                    if (_activeRequests == 0 && _retired && !_disposed)
                    {
                        _disposed = true;
                        dispose = true;
                    }
                }
                if (dispose)
                    DisposeHandler();
            }

            private void DisposeHandler()
            {
                try { _invoker.Dispose(); } catch { }
            }
        }

        private sealed class LeaseHttpContent : HttpContent
        {
            private readonly HttpContent _inner;
            private readonly Action _release;
            private int _released;

            public LeaseHttpContent(HttpContent inner, Action release)
            {
                _inner = inner;
                _release = release;
                foreach (var header in inner.Headers)
                    Headers.TryAddWithoutValidation(header.Key, header.Value);
            }

            protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
                _inner.CopyToAsync(stream);

            protected override Task<Stream> CreateContentReadStreamAsync() =>
                _inner.ReadAsStreamAsync();

            protected override bool TryComputeLength(out long length)
            {
                if (_inner.Headers.ContentLength is { } contentLength)
                {
                    length = contentLength;
                    return true;
                }
                length = 0;
                return false;
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _inner.Dispose();
                    if (Interlocked.Exchange(ref _released, 1) == 0)
                        _release();
                }
                base.Dispose(disposing);
            }
        }
    }

    /// <summary>Production implementation of the network seam; a single shared instance.</summary>
    internal sealed class NetworkClientFactory : INetworkClientFactory
    {
        public HttpClient CreateClient(TimeSpan timeout, string userAgent) =>
            NetworkService.CreateClient(timeout, userAgent);
    }
}
