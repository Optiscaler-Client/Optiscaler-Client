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

using System.Net;
using System.Net.Http;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.AppTests;

public sealed class NetworkServiceLifecycleTests
{
    [Fact]
    public async Task Configure_DisposesRetiredHandlerWhenIdleAndKeepsNewHandlerWorking()
    {
        var handlers = new List<TrackingHandler>();
        NetworkService.HandlerFactoryOverride = _ =>
        {
            var handler = new TrackingHandler();
            handlers.Add(handler);
            return handler;
        };
        try
        {
            NetworkService.Configure(ProxyConfig(1001));
            NetworkService.Configure(ProxyConfig(1002));

            Assert.Equal(2, handlers.Count);
            Assert.True(handlers[0].Disposed);
            Assert.False(handlers[1].Disposed);

            using var response = await NetworkService.GetHttpClient()
                .GetAsync("http://example.invalid/after-retire");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(1, handlers[1].CallCount);
            Assert.False(handlers[1].Disposed);
        }
        finally
        {
            NetworkService.ResetForTests();
        }
    }

    [Fact]
    public async Task Configure_DoesNotDisposeHandlerWithInFlightStreamedResponse()
    {
        var handlers = new List<TrackingHandler>();
        NetworkService.HandlerFactoryOverride = _ =>
        {
            var handler = new TrackingHandler();
            handlers.Add(handler);
            return handler;
        };
        try
        {
            NetworkService.Configure(ProxyConfig(2001));
            var first = handlers[0];
            first.Entered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            first.Release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            var client = NetworkService.GetHttpClient();
            var responseTask = client.SendAsync(
                new HttpRequestMessage(HttpMethod.Get, "http://example.invalid/stream"),
                HttpCompletionOption.ResponseHeadersRead);

            await first.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));

            NetworkService.Configure(ProxyConfig(2002));
            Assert.False(first.Disposed);

            first.Release.TrySetResult(true);
            using (var response = await responseTask.WaitAsync(TimeSpan.FromSeconds(3)))
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.False(first.Disposed);
                Assert.Equal("ok", await response.Content.ReadAsStringAsync());
            }

            Assert.True(first.Disposed);
        }
        finally
        {
            NetworkService.ResetForTests();
        }
    }

    [Fact]
    public async Task ConcurrentConfigureAndRequests_NeverTouchDisposedHandler()
    {
        var handlers = new List<TrackingHandler>();
        var handlersLock = new object();
        NetworkService.HandlerFactoryOverride = _ =>
        {
            var handler = new TrackingHandler();
            lock (handlersLock) handlers.Add(handler);
            return handler;
        };
        try
        {
            NetworkService.Configure(ProxyConfig(3000));
            var client = NetworkService.GetHttpClient();
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));

            var requestTasks = Enumerable.Range(0, 6).Select(worker => Task.Run(async () =>
            {
                for (var i = 0; i < 120; i++)
                {
                    using var response = await client.GetAsync(
                        $"http://example.invalid/w{worker}/i{i}", cts.Token);
                    Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                    Assert.Equal("ok", await response.Content.ReadAsStringAsync(cts.Token));
                }
            }, cts.Token)).ToArray();

            var reconfigureTask = Task.Run(() =>
            {
                for (var i = 1; i < 80; i++)
                {
                    NetworkService.Configure(ProxyConfig(3000 + i));
                    Thread.Sleep(1);
                }
            }, cts.Token);

            await Task.WhenAll(requestTasks.Append(reconfigureTask)).WaitAsync(TimeSpan.FromSeconds(20));

            TrackingHandler[] snapshot;
            lock (handlersLock) snapshot = handlers.ToArray();
            Assert.NotEmpty(snapshot);
            Assert.All(snapshot[..^1], handler => Assert.True(handler.Disposed));
            Assert.DoesNotContain(snapshot, handler => handler.DisposedDuringRequest);
        }
        finally
        {
            NetworkService.ResetForTests();
        }
    }

    [Fact]
    public async Task CreateClient_AfterRetire_StillCreatesWorkingDedicatedClient()
    {
        NetworkService.HandlerFactoryOverride = _ => new TrackingHandler();
        try
        {
            NetworkService.Configure(ProxyConfig(4001));
            NetworkService.Configure(ProxyConfig(4002));

            using var client = NetworkService.CreateClient(TimeSpan.FromSeconds(5), "LifecycleTest/1.0");
            using var response = await client.GetAsync("http://example.invalid/dedicated");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("ok", await response.Content.ReadAsStringAsync());
            Assert.Equal("LifecycleTest/1.0", client.DefaultRequestHeaders.UserAgent.ToString());
        }
        finally
        {
            NetworkService.ResetForTests();
        }
    }

    private static NetworkConfig ProxyConfig(int port) => new()
    {
        UseSystemProxy = false,
        ProxyType = "HTTP",
        ProxyHost = "127.0.0.1",
        ProxyPort = port
    };

    private sealed class TrackingHandler : HttpMessageHandler
    {
        private int _disposed;
        private int _callCount;
        private int _disposedDuringRequest;

        public TaskCompletionSource<bool>? Entered { get; set; }
        public TaskCompletionSource<bool>? Release { get; set; }
        public bool Disposed => Volatile.Read(ref _disposed) == 1;
        public bool DisposedDuringRequest => Volatile.Read(ref _disposedDuringRequest) == 1;
        public int CallCount => Volatile.Read(ref _callCount);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (Disposed)
            {
                Volatile.Write(ref _disposedDuringRequest, 1);
                throw new ObjectDisposedException(nameof(TrackingHandler));
            }

            Interlocked.Increment(ref _callCount);
            Entered?.TrySetResult(true);
            if (Release is not null)
                await Release.Task.ConfigureAwait(false);

            if (Disposed)
            {
                Volatile.Write(ref _disposedDuringRequest, 1);
                throw new ObjectDisposedException(nameof(TrackingHandler));
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("ok")
            };
        }

        protected override void Dispose(bool disposing)
        {
            Interlocked.Exchange(ref _disposed, 1);
            base.Dispose(disposing);
        }
    }
}
