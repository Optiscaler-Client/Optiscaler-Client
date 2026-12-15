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
using System.Threading;
using System.Threading.Tasks;
using OptiscalerClient.Helpers;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

public class HttpRetryHelperTests
{
    private const string Url = "https://example.test/resource";

    [Fact]
    public async Task GetWithRetryAsync_ReturnsSuccessWithoutRetrying()
    {
        var handler = new StubHandler((call, _) => Task.FromResult(Response(HttpStatusCode.OK, call)));
        using var client = new HttpClient(handler);

        var response = await HttpRetryHelper.GetWithRetryAsync(() => client, Url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task GetWithRetryAsync_403ThrowsRateLimitExceptionWithoutRetry()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(Response(HttpStatusCode.Forbidden)));
        using var client = new HttpClient(handler);

        await Assert.ThrowsAsync<GitHubRateLimitException>(
            () => HttpRetryHelper.GetWithRetryAsync(() => client, Url));

        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task GetWithRetryNoRateLimitAsync_403IsReturnedToCaller()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(Response(HttpStatusCode.Forbidden)));
        using var client = new HttpClient(handler);

        var response = await HttpRetryHelper.GetWithRetryNoRateLimitAsync(() => client, Url);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task GetWithRetryAsync_HttpErrorStatusIsNotRetried()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(Response(HttpStatusCode.NotFound)));
        using var client = new HttpClient(handler);

        var response = await HttpRetryHelper.GetWithRetryAsync(() => client, Url);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task GetWithRetryAsync_TransientFailureIsRetried()
    {
        var handler = new StubHandler((call, _) => call == 1
            ? throw new HttpRequestException("temporary failure")
            : Task.FromResult(Response(HttpStatusCode.OK)));
        using var client = new HttpClient(handler);

        var response = await HttpRetryHelper.GetWithRetryAsync(() => client, Url, maxRetries: 1);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task GetWithRetryAsync_DisposedClientIsReplacedFromFactory()
    {
        var disposedHandler = new StubHandler((_, _) => throw new ObjectDisposedException("HttpClient"));
        var healthyHandler = new StubHandler((_, _) => Task.FromResult(Response(HttpStatusCode.OK)));
        using var disposedClient = new HttpClient(disposedHandler);
        using var healthyClient = new HttpClient(healthyHandler);
        var clientRequests = 0;

        var response = await HttpRetryHelper.GetWithRetryAsync(() =>
        {
            clientRequests++;
            return clientRequests == 1 ? disposedClient : healthyClient;
        }, Url, maxRetries: 1);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, clientRequests);
        Assert.Equal(1, healthyHandler.CallCount);
    }

    [Fact]
    public async Task GetWithRetryAsync_CallerCancellationPropagatesImmediately()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(Response(HttpStatusCode.OK)));
        using var client = new HttpClient(handler);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => HttpRetryHelper.GetWithRetryAsync(() => client, Url, cancellationToken: cts.Token));

        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task GetWithRetryNoRateLimitAsync_CallerCancellationPropagatesImmediately()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(Response(HttpStatusCode.OK)));
        using var client = new HttpClient(handler);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => HttpRetryHelper.GetWithRetryNoRateLimitAsync(() => client, Url, cancellationToken: cts.Token));

        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task GetWithRetryNoRateLimitAsync_TransientFailureIsRetried()
    {
        var handler = new StubHandler((call, _) => call == 1
            ? throw new HttpRequestException("temporary failure")
            : Task.FromResult(Response(HttpStatusCode.OK)));
        using var client = new HttpClient(handler);

        var response = await HttpRetryHelper.GetWithRetryNoRateLimitAsync(() => client, Url, maxRetries: 1);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, handler.CallCount);
    }

    [Fact]
    public async Task GetWithRetryNoRateLimitAsync_DisposedClientIsReplacedFromFactory()
    {
        var disposedHandler = new StubHandler((_, _) => throw new ObjectDisposedException("HttpClient"));
        var healthyHandler = new StubHandler((_, _) => Task.FromResult(Response(HttpStatusCode.OK)));
        using var disposedClient = new HttpClient(disposedHandler);
        using var healthyClient = new HttpClient(healthyHandler);
        var clientRequests = 0;

        var response = await HttpRetryHelper.GetWithRetryNoRateLimitAsync(() =>
        {
            clientRequests++;
            return clientRequests == 1 ? disposedClient : healthyClient;
        }, Url, maxRetries: 1);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, clientRequests);
        Assert.Equal(1, healthyHandler.CallCount);
    }

    [Fact]
    public async Task GetWithRetryNoRateLimitAsync_PerAttemptTimeoutBecomesTimeoutException()
    {
        var handler = new StubHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return Response(HttpStatusCode.OK);
        });
        using var client = new HttpClient(handler);

        var error = await Assert.ThrowsAsync<TimeoutException>(
            () => HttpRetryHelper.GetWithRetryNoRateLimitAsync(() => client, Url, maxRetries: 0, timeoutSeconds: 0));

        Assert.Contains("Request timed out after 0s", error.Message);
    }

    [Fact]
    public async Task GetWithRetryAsync_CallerCancellationDuringBackoffPropagates()
    {
        var handler = new StubHandler((_, _) => throw new HttpRequestException("temporary failure"));
        using var client = new HttpClient(handler);
        using var cts = new CancellationTokenSource();

        var task = HttpRetryHelper.GetWithRetryAsync(() => client, Url, maxRetries: 3, cancellationToken: cts.Token);
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
    }

    [Fact]
    public async Task GetWithRetryAsync_PerAttemptTimeoutBecomesTimeoutException()
    {
        var handler = new StubHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return Response(HttpStatusCode.OK);
        });
        using var client = new HttpClient(handler);

        var error = await Assert.ThrowsAsync<TimeoutException>(
            () => HttpRetryHelper.GetWithRetryAsync(() => client, Url, maxRetries: 0, timeoutSeconds: 0));

        Assert.Contains("Request timed out after 0s", error.Message);
    }

    [Fact]
    public async Task DownloadToFileAsync_PublishesOnlyACompleteFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "optic-download-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, "package.zip");
        var handler = new StubHandler((_, _) => Task.FromResult(Response(HttpStatusCode.OK)));
        using var client = new HttpClient(handler);

        try
        {
            await HttpRetryHelper.DownloadToFileAsync(() => client, Url, dest);

            Assert.Equal("attempt 1", File.ReadAllText(dest));
            Assert.False(File.Exists(dest + ".part"));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task DownloadToFileAsync_InterruptedBodyLeavesNoPartialOrOverwrittenDestination()
    {
        var dir = Path.Combine(Path.GetTempPath(), "optic-download-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, "package.zip");
        File.WriteAllText(dest, "original");
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new PartialStream())
        }));
        using var client = new HttpClient(handler);

        try
        {
            await Assert.ThrowsAsync<IOException>(() =>
                HttpRetryHelper.DownloadToFileAsync(() => client, Url, dest, maxRetries: 0));

            Assert.Equal("original", File.ReadAllText(dest));
            Assert.False(File.Exists(dest + ".part"));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task DownloadToFileAsync_PreCancelledTokenMakesNoRequest()
    {
        var dir = Path.Combine(Path.GetTempPath(), "optic-download-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var dest = Path.Combine(dir, "package.zip");
        var handler = new StubHandler((_, _) => Task.FromResult(Response(HttpStatusCode.OK)));
        using var client = new HttpClient(handler);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                HttpRetryHelper.DownloadToFileAsync(() => client, Url, dest, cancellationToken: cts.Token));

            Assert.Equal(0, handler.CallCount);
            Assert.False(File.Exists(dest));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    /// <summary>Yields a few bytes, then fails the way a dropped connection does mid-download.</summary>
    private sealed class PartialStream : Stream
    {
        private bool _firstRead = true;

        public override async ValueTask<int> ReadAsync(
            Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            if (!_firstRead)
                throw new IOException("connection reset mid-body");
            _firstRead = false;
            var bytes = System.Text.Encoding.UTF8.GetBytes("PARTIAL");
            bytes.CopyTo(buffer);
            return bytes.Length;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static HttpResponseMessage Response(HttpStatusCode statusCode, int attempt = 1)
        => new(statusCode)
        {
            Content = new StringContent($"attempt {attempt}")
        };

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<int, CancellationToken, Task<HttpResponseMessage>> _responseFactory;

        public StubHandler(Func<int, CancellationToken, Task<HttpResponseMessage>> responseFactory)
            => _responseFactory = responseFactory;

        public int CallCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => _responseFactory(++CallCount, cancellationToken);
    }
}
