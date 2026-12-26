// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net;
using System.Net.Http;
using OptiscalerClient.Services;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests;

/// <summary>Verifies the cover service no longer builds its own HttpClient behind the seams.</summary>
public sealed class GameMetadataServiceNetworkTests
{
    [Fact]
    public async Task CoverLookup_UsesFactoryClientWithCoverTimeoutAndUserAgent()
    {
        var factory = new RecordingNetworkClientFactory();
        var service = new GameMetadataService(networkClientFactory: factory);

        var imageUrl = await service.FetchCoverImageUrlAsync("A Test Game");

        Assert.Equal(1, factory.CreateCount);
        Assert.Equal(TimeSpan.FromSeconds(10), factory.Timeout);
        Assert.Equal("OptiscalerClient/1.0", factory.UserAgent);
        Assert.Contains(factory.Handler.Requests,
            request => request.AbsolutePath == "/api/storesearch/");
        Assert.Contains("424242", imageUrl ?? string.Empty);
    }

    [Fact]
    public async Task CoverLookup_ReportsFailureThroughInjectedDiagnosticSink()
    {
        var factory = new RecordingNetworkClientFactory { FailRequests = true };
        var sink = new CapturingDiagnosticSink();
        var service = new GameMetadataService(networkClientFactory: factory, diagnostics: sink);

        Assert.Null(await service.FetchCoverImageUrlAsync("A Test Game"));
        Assert.Contains(sink.Messages, message => message.Contains("boom", StringComparison.Ordinal));
    }

    private sealed class RecordingNetworkClientFactory : INetworkClientFactory
    {
        public RecordingHandler Handler { get; } = new();
        public int CreateCount { get; private set; }
        public TimeSpan Timeout { get; private set; }
        public string UserAgent { get; private set; } = string.Empty;
        public bool FailRequests { get; set; }

        public HttpClient CreateClient(TimeSpan timeout, string userAgent)
        {
            CreateCount++;
            Timeout = timeout;
            UserAgent = userAgent;
            Handler.FailRequests = FailRequests;
            return new HttpClient(Handler, disposeHandler: false) { Timeout = timeout };
        }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = new();
        public bool FailRequests { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!);
            if (FailRequests)
                throw new HttpRequestException("boom");

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"total\":1,\"items\":[{\"id\":424242}]}")
            });
        }
    }
}
