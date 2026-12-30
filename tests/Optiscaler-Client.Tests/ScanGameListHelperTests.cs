// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using Xunit;

namespace OptiscalerClient.Tests;

public class ScanGameListHelperTests
{
    private static Game Game(string name, GamePlatform platform, string path, string appId = "")
        => new() { Name = name, Platform = platform, InstallPath = path, AppId = appId };

    [Fact]
    public void Deduplicate_CollapsesSameInstallDirFromDifferentLaunchers()
    {
        var steam = Game("Cyberpunk 2077", GamePlatform.Steam, "/games/Cyberpunk 2077", "1091500");
        var heroic = Game("Cyberpunk 2077", GamePlatform.GOG, "/games/Cyberpunk 2077/", "gog-123");
        var other = Game("Alan Wake 2", GamePlatform.Steam, "/games/Alan Wake 2", "1264520");

        var result = ScanGameListHelper.Deduplicate([steam, heroic, other]);

        Assert.Equal(2, result.Count);
        Assert.Same(steam, result[0]);
        Assert.Same(other, result[1]);
    }

    [Fact]
    public void Deduplicate_TreatsWindowsSeparatorsAndCasingAsTheSameDir()
    {
        var games = new[]
        {
            Game("A", GamePlatform.Epic, @"C:\Games\A"),
            Game("A again", GamePlatform.Epic, @"c:/games/A/"),
            Game("B", GamePlatform.Epic, @"C:\Games\B")
        };

        var result = ScanGameListHelper.Deduplicate(games);

        Assert.Equal(2, result.Count);
        Assert.Equal("A", result[0].Name);
        Assert.Equal("B", result[1].Name);
    }

    [Fact]
    public void Deduplicate_DoesNotMergePathlessGamesWithDifferentNames()
    {
        var games = new[]
        {
            Game("Manual A", GamePlatform.Manual, "", "id-a"),
            Game("Manual B", GamePlatform.Manual, "", "id-b")
        };

        Assert.Equal(2, ScanGameListHelper.Deduplicate(games).Count);
    }

    [Fact]
    public void Merge_KeepsWhatTheUserSet_AndRefreshesWhatTheScanDetects()
    {
        var saved = Game("Renamed by user", GamePlatform.Steam, "/games/a", "old-id");
        saved.IsFavorite = true;
        saved.IsHidden = true;
        saved.InstalledDlssNrOnAmdMode = "daniel-and-opti";
        saved.UpscalingQualitySettings = new GameUpscalingQualitySettings();
        saved.DlssVersion = "3.1";
        var found = Game("Original name", GamePlatform.Steam, "/GAMES/a", "new-id");
        found.FsrVersion = "3.1.4";

        var result = Assert.Single(ScanGameListHelper.MergeIntoLibrary([saved], [found], hideWithoutUpscaler: false));

        Assert.Equal("Renamed by user", result.Name);
        Assert.True(result.IsFavorite);
        Assert.True(result.IsHidden);
        Assert.Equal("daniel-and-opti", result.InstalledDlssNrOnAmdMode);
        Assert.NotNull(result.UpscalingQualitySettings);
        Assert.Equal("new-id", result.AppId);
        Assert.Equal("3.1.4", result.FsrVersion);
        Assert.Null(result.DlssVersion);
    }

    [Fact]
    public void Merge_KeepsTheLibraryOrder_AndPlacesNewGamesNextToTheirNeighbour()
    {
        var a = Game("A", GamePlatform.Steam, "/games/a");
        var c = Game("C", GamePlatform.Steam, "/games/c");
        var gone = Game("Gone", GamePlatform.Steam, "/games/gone");
        var manual = Game("Manual", GamePlatform.Manual, "/games/manual");
        Game[] scan =
        [
            Game("A", GamePlatform.Steam, "/games/a"),
            Game("B", GamePlatform.Steam, "/games/b"),
            Game("C", GamePlatform.Steam, "/games/c"),
            Game("Manual again", GamePlatform.Steam, "/games/manual")
        ];

        string[] Names(params Game[] library) =>
            ScanGameListHelper.MergeIntoLibrary(library, scan, false).Select(g => g.Name).ToArray();

        Assert.Equal(["C", "Manual", "A", "B"], Names(c, gone, manual, a));
        Assert.Equal(["Manual", "A", "B", "C"], Names(manual, a, c));
        Assert.Equal(["A", "B", "C", "Manual again"], Names());
    }

    [Fact]
    public void Merge_OnlyRevealsGamesThatTheScanItselfHid()
    {
        var byUser = Game("By user", GamePlatform.Steam, "/games/user");
        byUser.IsHidden = true;
        Game[] Scan() => [Game("By scan", GamePlatform.Steam, "/games/scan"), Game("By user", GamePlatform.Steam, "/games/user")];

        var library = ScanGameListHelper.MergeIntoLibrary([byUser], Scan(), hideWithoutUpscaler: true);
        Assert.All(library, game => Assert.True(game.IsHidden));

        library = ScanGameListHelper.MergeIntoLibrary(library, Scan(), hideWithoutUpscaler: false);
        Assert.Equal(["By user"], library.Where(game => game.IsHidden).Select(game => game.Name));
    }

    [Fact]
    public void Order_RestoresPlatformThenNameOrdering()
    {
        var games = new[]
        {
            Game("Zelda", GamePlatform.Steam, "/games/zelda"),
            Game("Alan Wake 2", GamePlatform.Epic, "/games/alan"),
            Game("Baldur's Gate 3", GamePlatform.Steam, "/games/bg3"),
            Game("A Plague Tale", GamePlatform.Epic, "/games/plague")
        };

        var result = ScanGameListHelper.Order(games);

        // Platform is the primary key (Steam=0, Epic=1), name the secondary one.
        Assert.Equal(
            ["Baldur's Gate 3", "Zelda", "A Plague Tale", "Alan Wake 2"],
            result.Select(g => g.Name));
    }
}
