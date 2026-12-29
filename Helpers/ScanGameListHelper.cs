// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Models;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Pure list-level scan behavior: collapsing the same installation reported by more than one
/// launcher and restoring the platform-then-name ordering. Kept out of GameScannerService so it
/// can be regression-tested without Avalonia or launcher filesystem access.
/// </summary>
public static class ScanGameListHelper
{
    /// <summary>
    /// Keeps the first report for each installation. Different launchers can legitimately see the
    /// same directory (Heroic's Epic/GOG libraries vs. the native launchers, a Lutris shortcut to
    /// a Steam game, a custom folder overlapping a library), and the un-merged list made the game
    /// appear twice in the UI with two different AppIds.
    /// </summary>
    public static List<Game> Deduplicate(IEnumerable<Game> games)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<Game>();

        foreach (var game in games)
        {
            if (seen.Add(Identity(game)))
                result.Add(game);
        }

        return result;
    }

    /// <summary>
    /// The ordering the scan result had before the parallel-analysis pass swapped ConcurrentBag
    /// for an indexed array. Keep the default string comparer: changing it here would reorder
    /// titles relative to what users saw in 1.0.9.
    /// </summary>
    public static List<Game> Order(IEnumerable<Game> games) =>
        games.OrderBy(g => g.Platform).ThenBy(g => g.Name).ToList();

    private static string Identity(Game game)
    {
        // Case-insensitive like EpicScanner's existing cross-launcher dedupe: the same NTFS game
        // directory often reaches us as "C:\Games\X" from one launcher and "c:/games/x" from
        // another (Wine/Proton paths on Linux included).
        var path = game.InstallPath;
        if (!string.IsNullOrWhiteSpace(path))
            return path.Replace('\\', '/').TrimEnd('/');

        // Games without a path (manual entries with only a name) must not all collapse into one.
        return $"{game.Platform}|{game.Name}|{game.AppId}";
    }
}
