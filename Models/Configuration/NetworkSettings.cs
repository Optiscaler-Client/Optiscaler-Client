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

using System.Collections.Generic;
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
