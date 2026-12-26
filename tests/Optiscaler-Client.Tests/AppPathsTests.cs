// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.IO;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

public sealed class AppPathsTests
{
    [Fact]
    public void ResolveAppDataRoot_OverrideWinsAndIsNotNested()
    {
        var result = AppPaths.ResolveAppDataRoot(
            "/tmp/custom-root", "/home/me/.config", "/xdg", "/home/me", "/app");

        Assert.Equal("/tmp/custom-root", result);
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("")]
    [InlineData(null)]
    public void ResolveAppDataRoot_UsesSpecialFolderWhenNoOverride(string? overrideRoot)
    {
        var result = AppPaths.ResolveAppDataRoot(
            overrideRoot, "/home/me/.config", "/xdg", "/home/me", "/app");

        Assert.Equal(Path.Combine("/home/me/.config", "OptiscalerClient"), result);
    }

    [Fact]
    public void ResolveAppDataRoot_FallsBackToXdgConfigHome()
    {
        var result = AppPaths.ResolveAppDataRoot(null, "", "/xdg/config", "/home/me", "/app");

        Assert.Equal(Path.Combine("/xdg/config", "OptiscalerClient"), result);
    }

    [Fact]
    public void ResolveAppDataRoot_FallsBackToHomeDotConfig()
    {
        var result = AppPaths.ResolveAppDataRoot(null, "", "", "/home/me", "/app");

        Assert.Equal(Path.Combine("/home/me", ".config", "OptiscalerClient"), result);
    }

    [Fact]
    public void ResolveAppDataRoot_FallsBackToBaseDirectoryAsLastResort()
    {
        var result = AppPaths.ResolveAppDataRoot(null, "", "", "", "/app/base");

        Assert.Equal(Path.Combine("/app/base", "OptiscalerClient"), result);
    }

    [Fact]
    public void GetAppDataRoot_UsesTestOverrideAndCreatesIt()
    {
        var root = AppPaths.GetAppDataRoot();

        Assert.Equal(TestAppEnvironment.Root, root);
        Assert.True(Directory.Exists(root));
    }
}
