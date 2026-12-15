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

using System;
using System.Collections.Generic;
using System.Linq;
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
