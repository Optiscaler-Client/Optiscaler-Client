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

namespace OptiscalerClient.Services;

/// <summary>
/// Stable secret identifiers used to move credentials out of config.json into an OS keyring
/// (or the owner-only file fallback).
/// </summary>
public static class SecretKeys
{
    public const string ProxyPassword = "proxy-password";
    public const string SteamGridDBApiKey = "steamgriddb-api-key";
    public const string LastCoverSearchApiKey = "last-cover-search-api-key";
}

/// <summary>
/// Minimal secret storage seam. Implementations must never log secret values. An empty or null
/// value in <see cref="Set"/> clears the stored secret.
/// </summary>
public interface ISecretStore
{
    /// <summary>Returns the stored secret, or null when it is not present.</summary>
    string? Get(string key);

    /// <summary>Stores (or clears, when null/empty) a secret under a stable key.</summary>
    void Set(string key, string? value);

    /// <summary>Removes any stored secret for the key. Missing entries are not an error.</summary>
    void Delete(string key);
}
