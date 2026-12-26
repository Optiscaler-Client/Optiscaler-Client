// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Serialization;
using OptiscalerClient.Models;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Pure parsing of Heroic's installed.json libraries (GOG and Legendary/Epic). Kept separate
/// from <c>HeroicScanner</c> so the differing JSON shapes can be tested without Avalonia.
/// </summary>
public static class HeroicLibraryHelper
{
    /// <summary>One normalized library entry, before filesystem/presence checks.</summary>
    public sealed record Entry(
        string AppId,
        string? Title,
        string InstallPath,
        bool IsDlc,
        string OsPlatform,
        GamePlatform Platform);

    private sealed class LibraryGame
    {
        // Legendary uses camelCase "appName"; the GOG store uses snake_case "app_name".
        [JsonPropertyName("appName")]
        public string? AppNameCamel { get; set; }

        [JsonPropertyName("app_name")]
        public string? AppNameSnake { get; set; }

        [JsonIgnore]
        public string AppId => AppNameCamel ?? AppNameSnake ?? string.Empty;

        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("install_path")]
        public string InstallPath { get; set; } = string.Empty;

        [JsonPropertyName("platform")]
        public string OsPlatform { get; set; } = string.Empty;

        [JsonPropertyName("is_dlc")]
        public bool IsDlc { get; set; }
    }

    /// <summary>GOG's installed.json maps a store key to a list of games.</summary>
    public static List<Entry> ParseGog(string json)
    {
        var libraries = JsonSerializer.Deserialize<Dictionary<string, List<LibraryGame>>>(json);
        var games = libraries?.Values.FirstOrDefault() ?? new List<LibraryGame>();
        return games
            .Select(x => new Entry(x.AppId, x.Title, x.InstallPath, x.IsDlc, x.OsPlatform, GamePlatform.GOG))
            .ToList();
    }

    /// <summary>Legendary's installed.json maps an app name to a single game.</summary>
    public static List<Entry> ParseEpic(string json)
    {
        var games = JsonSerializer.Deserialize<Dictionary<string, LibraryGame>>(json);
        return (games?.Values ?? Enumerable.Empty<LibraryGame>())
            .Select(x => new Entry(x.AppId, x.Title, x.InstallPath, x.IsDlc, x.OsPlatform, GamePlatform.Epic))
            .ToList();
    }

    /// <summary>
    /// Applies the same filters as the scanner (no DLC, Windows titles only) and produces games.
    /// Install-path existence is deliberately left to the caller: it needs the filesystem.
    /// </summary>
    public static List<Game> SelectGames(IEnumerable<Entry> entries)
    {
        var games = new List<Game>();

        foreach (var entry in entries)
        {
            if (entry.IsDlc || !string.Equals(entry.OsPlatform, "windows", StringComparison.OrdinalIgnoreCase))
                continue;

            var installPath = entry.InstallPath ?? string.Empty;
            var name = !string.IsNullOrWhiteSpace(entry.Title)
                ? entry.Title
                : string.IsNullOrEmpty(installPath)
                    ? null
                    : Path.GetFileName(Path.TrimEndingDirectorySeparator(installPath));
            if (string.IsNullOrEmpty(name)) continue;

            games.Add(new Game
            {
                AppId = entry.AppId ?? string.Empty,
                Name = name,
                InstallPath = installPath,
                Platform = entry.Platform
            });
        }

        return games;
    }
}
