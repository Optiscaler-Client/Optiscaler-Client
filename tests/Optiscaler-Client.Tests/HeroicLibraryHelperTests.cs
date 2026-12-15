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

public class HeroicLibraryHelperTests
{
    [Fact]
    public void ParseGog_ResolvesSnakeCaseAppIdAndFirstLibrary()
    {
        var json = """
            {
              "library": [{"app_name":"gog-1","title":"GOG Game","install_path":"/games/gog","platform":"Windows"}],
              "ignored": [{"app_name":"other","install_path":"/games/other","platform":"windows"}]
            }
            """;

        var entries = HeroicLibraryHelper.ParseGog(json);

        Assert.Single(entries);
        Assert.Equal("gog-1", entries[0].AppId);
        Assert.Equal("GOG Game", entries[0].Title);
        Assert.Equal(GamePlatform.GOG, entries[0].Platform);
    }

    [Fact]
    public void ParseEpic_ResolvesCamelCaseAppId()
    {
        var json = """
            {"app-1":{"appName":"epic-1","title":"Epic Game","install_path":"/games/epic","platform":"windows"}}
            """;

        var entries = HeroicLibraryHelper.ParseEpic(json);

        Assert.Single(entries);
        Assert.Equal("epic-1", entries[0].AppId);
        Assert.Equal("Epic Game", entries[0].Title);
        Assert.Equal(GamePlatform.Epic, entries[0].Platform);
    }

    [Fact]
    public void SelectGames_FiltersDlcAndNonWindowsAndFallsBackToFolderName()
    {
        var twoPath = "/games/two" + Path.DirectorySeparatorChar;
        var entries = new[]
        {
            new HeroicLibraryHelper.Entry("id1", "Named Game", "/games/one", false, "Windows", GamePlatform.GOG),
            new HeroicLibraryHelper.Entry("id2", null, twoPath, false, "winDOWS", GamePlatform.Epic),
            new HeroicLibraryHelper.Entry("id3", "DLC", "/games/dlc", true, "windows", GamePlatform.GOG),
            new HeroicLibraryHelper.Entry("id4", "Linux only", "/games/linux", false, "linux", GamePlatform.GOG),
            new HeroicLibraryHelper.Entry("id5", null, "", false, "windows", GamePlatform.GOG)
        };

        var games = HeroicLibraryHelper.SelectGames(entries);

        Assert.Equal(2, games.Count);
        Assert.Equal("Named Game", games[0].Name);
        Assert.Equal(GamePlatform.GOG, games[0].Platform);
        Assert.Equal("two", games[1].Name);
        Assert.Equal("id2", games[1].AppId);
        Assert.Equal(GamePlatform.Epic, games[1].Platform);
    }
}
