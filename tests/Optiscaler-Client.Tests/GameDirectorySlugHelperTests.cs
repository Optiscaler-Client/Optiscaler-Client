// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.RegularExpressions;
using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class GameDirectorySlugHelperTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ComputeGameSlug_BlankInputReturnsFallback(string? path)
        => Assert.Equal("unknown_00000000", GameDirectorySlugHelper.ComputeGameSlug(path!));

    [Fact]
    public void ComputeGameSlug_IsDeterministicAndEndsWithEightHexDigits()
    {
        var slug = GameDirectorySlugHelper.ComputeGameSlug("/tmp/games/My Game/bin");

        Assert.Equal(slug, GameDirectorySlugHelper.ComputeGameSlug("/tmp/games/My Game/bin"));
        Assert.Matches(new Regex("_[0-9a-f]{8}$"), slug);
    }

    [Fact]
    public void ComputeGameSlug_CaseAndSeparatorDifferencesProduceSameSlug()
    {
        var first = GameDirectorySlugHelper.ComputeGameSlug("/tmp/games/My Game/bin/");
        var second = GameDirectorySlugHelper.ComputeGameSlug("/tmp/GAMES/my game/bin");

        Assert.Equal(first, second);
    }

    [Fact]
    public void ComputeGameSlug_WindowsDrivePathIsNormalizedOnEveryPlatform()
    {
        var slug = GameDirectorySlugHelper.ComputeGameSlug(@"C:\Games\My Game\bin");

        Assert.StartsWith("my_game_bin_", slug);
    }

    [Fact]
    public void ComputeGameSlug_SanitizesReadableSuffix()
    {
        var slug = GameDirectorySlugHelper.ComputeGameSlug("/tmp/games/My Game (UE5)");

        Assert.StartsWith("games_my_game", slug);
        Assert.DoesNotContain("(", slug);
        Assert.DoesNotContain(")", slug);
    }

    [Fact]
    public void ComputeGameSlug_DifferentDirectoriesProduceDifferentSlugs()
    {
        Assert.NotEqual(
            GameDirectorySlugHelper.ComputeGameSlug("/tmp/games/GameA/bin"),
            GameDirectorySlugHelper.ComputeGameSlug("/tmp/games/GameB/bin"));
    }
}
