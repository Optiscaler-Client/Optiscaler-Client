// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Serialization;

namespace OptiscalerClient.Models;

/// <summary>
/// Network and proxy configuration.
/// </summary>
public class NetworkConfig
{
    /// <summary>When true (default), the OS proxy / HTTP_PROXY env vars are used. When false, the explicit settings below apply.</summary>
    public bool UseSystemProxy { get; set; } = true;
    /// <summary>Proxy protocol: "HTTPS" (HTTP CONNECT tunneling) or "SOCKS5".</summary>
    public string ProxyType { get; set; } = "HTTPS";
    /// <summary>Proxy server hostname or IP address.</summary>
    public string? ProxyHost { get; set; } = null;
    /// <summary>Proxy server port number.</summary>
    public int? ProxyPort { get; set; } = null;
    /// <summary>Whether the proxy requires authentication credentials.</summary>
    public bool ProxyRequiresAuth { get; set; } = false;
    /// <summary>Username for authenticated proxies.</summary>
    public string? ProxyUsername { get; set; } = null;
    /// <summary>Password for authenticated proxies. Persisted via <see cref="Services.ISecretStore"/>, never in config.json.</summary>
    [JsonIgnore]
    public string? ProxyPassword { get; set; } = null;

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

/// <summary>Proxy settings container; <see cref="NetworkConfig"/> stays the wire type.</summary>
public sealed class NetworkSettings
{
    public NetworkConfig Values { get; set; } = new();
}
