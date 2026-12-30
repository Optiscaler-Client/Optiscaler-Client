// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests.Services;

public sealed class CustomFolderScanTests
{
    [Theory]
    [InlineData("uplay_install.state", GamePlatform.Ubisoft)]
    [InlineData("uplay_install.manifest", GamePlatform.Ubisoft)]
    [InlineData("readme.txt", GamePlatform.Custom)]
    public async Task CustomFolder_RecognizesUbisoftConnectInstalls(string fileInGameFolder, GamePlatform expected)
    {
        using var fixture = new TempDirectoryFixture("custom-folder-scan");
        var gameDir = Directory.CreateDirectory(Path.Combine(fixture.Root, "Some Game")).FullName;
        File.WriteAllText(Path.Combine(gameDir, "somegame.exe"), "");
        File.WriteAllText(Path.Combine(gameDir, fileInGameFolder), "");
        var scanner = new GameScannerService(Array.Empty<IGameScanner>());

        var games = await scanner.ScanAllGamesAsync(new ScanSourcesConfig { CustomFolders = [fixture.Root] });

        var game = Assert.Single(games);
        Assert.Equal(expected, game.Platform);
        Assert.Equal("Some Game", game.Name);
    }
}
