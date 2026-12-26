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

namespace OptiscalerClient.Tests;

/// <summary>
/// Deterministic in-memory <see cref="HttpMessageHandler"/> shared by the network-facing test
/// suites. Supports a per-request responder, a call-count-aware responder, or URL routing.
/// </summary>
internal sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, int, CancellationToken, Task<HttpResponseMessage>>? _handler;
    private readonly Dictionary<string, Func<HttpResponseMessage>> _routes = new(StringComparer.Ordinal);

    public int CallCount { get; private set; }

    public FakeHttpHandler()
        : this(new Dictionary<string, Func<HttpResponseMessage>>(StringComparer.Ordinal))
    {
    }

    public FakeHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
        => _handler = (request, _, _) => Task.FromResult(respond(request));

    public FakeHttpHandler(Func<int, CancellationToken, Task<HttpResponseMessage>> respond)
        => _handler = (_, call, cancellationToken) => respond(call, cancellationToken);

    public FakeHttpHandler(Dictionary<string, Func<HttpResponseMessage>> routes)
    {
        _routes = new Dictionary<string, Func<HttpResponseMessage>>(routes, StringComparer.Ordinal);
    }

    public void Add(string url, Func<HttpResponseMessage> response) => _routes[url] = response;

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        CallCount++;
        if (_handler is not null)
            return _handler(request, CallCount, cancellationToken);

        var url = request.RequestUri?.ToString() ?? string.Empty;
        if (_routes.TryGetValue(url, out var response))
            return Task.FromResult(response());

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent(string.Empty)
        });
    }
}
