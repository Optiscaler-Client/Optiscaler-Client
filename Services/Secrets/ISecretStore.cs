// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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
