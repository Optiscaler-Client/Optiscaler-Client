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

using System.IO;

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
