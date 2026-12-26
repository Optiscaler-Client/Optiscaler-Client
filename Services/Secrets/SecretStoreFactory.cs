// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Services;

/// <summary>
/// Selects the platform secret backend: Windows Credential Manager on Windows, Secret Service
/// via secret-tool on Linux desktops, and an owner-only 0600 file store as the always-available
/// fallback.
/// </summary>
public static class SecretStoreFactory
{
    public static ISecretStore CreateForAppDataRoot(string appDataRoot)
    {
        if (string.IsNullOrWhiteSpace(appDataRoot))
            throw new System.ArgumentException("AppData root must not be empty.", nameof(appDataRoot));

        return Create(Path.Combine(appDataRoot, "secrets"));
    }

    public static ISecretStore CreateForConfigDirectory(string configDirectory)
    {
        if (string.IsNullOrWhiteSpace(configDirectory))
            throw new System.ArgumentException("Config directory must not be empty.", nameof(configDirectory));

        return Create(Path.Combine(configDirectory, "secrets"));
    }

    private static ISecretStore Create(string secretDirectory)
    {
        var fileFallback = new FileSecretStore(secretDirectory);
        if (OperatingSystem.IsWindows())
            return new FallbackSecretStore(new WindowsCredentialStore(), fileFallback);
        if (OperatingSystem.IsLinux() && LinuxSecretServiceStore.IsAvailable())
            return new FallbackSecretStore(new LinuxSecretServiceStore(), fileFallback);
        return fileFallback;
    }
}
