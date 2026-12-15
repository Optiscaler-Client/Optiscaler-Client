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
