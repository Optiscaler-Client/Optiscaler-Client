// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Models;

namespace OptiscalerClient.Services;

internal static class GameLibraryFilterService
{
    internal static IEnumerable<Game> Sort(IEnumerable<Game> games, LibrarySortMode mode) => mode switch
    {
        LibrarySortMode.NameAscending => games.OrderBy(game => game.Name, StringComparer.CurrentCultureIgnoreCase),
        LibrarySortMode.NameDescending => games.OrderByDescending(game => game.Name, StringComparer.CurrentCultureIgnoreCase),
        LibrarySortMode.Platform => games.OrderBy(game => game.Platform)
            .ThenBy(game => game.Name, StringComparer.CurrentCultureIgnoreCase),
        _ => games
    };

    internal static IEnumerable<Game> Apply(IEnumerable<Game> games, LibraryFilters filters,
        Func<Game, CompatibilityStatus?> compatibility)
    {
        if (filters.Platform.HasValue)
            games = games.Where(game => game.Platform == filters.Platform);

        if (filters.Technology.HasValue)
            games = games.Where(game => filters.Technology switch
            {
                LibraryTechnology.Dlss => !string.IsNullOrEmpty(game.DlssVersion),
                LibraryTechnology.Fsr => !string.IsNullOrEmpty(game.FsrVersion),
                LibraryTechnology.Xess => !string.IsNullOrEmpty(game.XessVersion),
                LibraryTechnology.FrameGeneration => !string.IsNullOrEmpty(game.DlssFrameGenVersion) ||
                    game.FrameGenerationSettings is { Route: not FrameGenerationRoute.Disabled },
                _ => true
            });

        if (!string.IsNullOrEmpty(filters.InstalledVersion))
            games = games.Where(game => game.IsOptiscalerInstalled &&
                string.Equals(game.OptiscalerVersion, filters.InstalledVersion, StringComparison.OrdinalIgnoreCase));

        // Last on purpose: the lookup falls back to fuzzy matching, so run it on as few games as possible.
        if (filters.Compatibility.HasValue)
            games = games.Where(game => (compatibility(game) ?? CompatibilityStatus.Unconfirmed) == filters.Compatibility);

        return games;
    }
}
