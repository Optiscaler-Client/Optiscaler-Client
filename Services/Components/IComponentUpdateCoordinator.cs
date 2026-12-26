// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Services.Components;

/// <summary>Startup release check: cooldown, staggered fetches, cache merges and status flags.</summary>
public interface IComponentUpdateCoordinator
{
    Task CheckForUpdatesAsync();
    bool IsUpdateAvailable(string? localVersion, string? remoteVersion);
}
