// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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

    public FakeHttpHandler(params (string Url, Func<HttpResponseMessage> Response)[] routes)
    {
        _routes = new Dictionary<string, Func<HttpResponseMessage>>(StringComparer.Ordinal);
        foreach (var (url, response) in routes)
            _routes[url] = response;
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
