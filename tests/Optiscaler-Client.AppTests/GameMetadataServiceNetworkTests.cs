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
using OptiscalerClient.Services;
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

    private sealed class CapturingDiagnosticSink : IDiagnosticSink
    {
        public List<string> Messages { get; } = new();

        public void Log(string message) => Messages.Add(message);

        public void Log(Func<string> messageFactory) => Messages.Add(messageFactory());
    }
}
