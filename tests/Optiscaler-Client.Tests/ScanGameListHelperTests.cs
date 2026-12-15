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
