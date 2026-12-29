// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Services;

/// <summary>
/// Creates HTTP clients through the application's configured network/proxy settings.
/// Timeout and User-Agent stay caller-owned: cover downloads use a shorter timeout than
/// release downloads without bypassing the proxy configuration.
/// </summary>
public interface INetworkClientFactory
{
    HttpClient CreateClient(TimeSpan timeout, string userAgent);
}
