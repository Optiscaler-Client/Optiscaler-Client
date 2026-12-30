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

    /// <summary>
    /// Merges a scan into the current library. Known games keep their own object, so everything the
    /// scan can't know (favorite, hidden, per-game settings, NR mod records) survives; only what the
    /// scan detects is refreshed. The library order is kept, and each new game goes right after the
    /// one that precedes it in the scan. Manual games always stay; other games not scanned are dropped.
    /// </summary>
    public static List<Game> MergeIntoLibrary(IReadOnlyList<Game> library, IEnumerable<Game> scanned, bool hideWithoutUpscaler)
    {
        var known = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
        foreach (var game in library)
        {
            if (!string.IsNullOrEmpty(game.InstallPath)) known.TryAdd(game.InstallPath, game);
        }

        var merged = library.Where(g => g.IsManual).ToList();
        var paths = merged.Select(g => g.InstallPath).ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var found in scanned)
        {
            if (!paths.Add(found.InstallPath)) continue;

            var game = found;
            if (known.TryGetValue(found.InstallPath, out var existing))
            {
                game = existing;
                UpdateFromScan(game, found);
            }

            if (game.HiddenByScan) game.IsHidden = game.HiddenByScan = false;
            if (hideWithoutUpscaler && !game.HasUpscaler && !game.IsHidden) game.IsHidden = game.HiddenByScan = true;

            merged.Add(game);
        }

        var kept = merged.ToHashSet();
        var result = library.Where(kept.Contains).ToList();
        var placed = result.ToHashSet();
        for (int i = 0; i < merged.Count; i++)
        {
            if (placed.Add(merged[i]))
                result.Insert(i == 0 ? 0 : result.IndexOf(merged[i - 1]) + 1, merged[i]);
        }

        return result;
    }

    private static void UpdateFromScan(Game game, Game found)
    {
        game.Platform = found.Platform;
        game.AppId = found.AppId;
        game.ExecutablePath = found.ExecutablePath;
        if (string.IsNullOrWhiteSpace(game.Name)) game.Name = found.Name;
        if (string.IsNullOrEmpty(game.CoverImageUrl) || !File.Exists(game.CoverImageUrl)) game.CoverImageUrl = found.CoverImageUrl;
        ScanAnalysisCacheEntry.FromGame(found, default).ApplyTo(game);
    }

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
