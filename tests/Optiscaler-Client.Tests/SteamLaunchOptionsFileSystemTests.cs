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

/// <summary>
/// Filesystem-facing half of the Steam launch-options editor. A bad write corrupts Steam's
/// localconfig.vdf or silently loses the user's options, so the injectable home/probe seams are
/// exercised with isolated temp directories instead of the real user profile.
/// </summary>
public sealed class SteamLaunchOptionsFileSystemTests : IDisposable
{
    private const string AppId = "1091500";
    private const string Launcher = "'/home/me/.local/share/Steam/dlssnr-linux/launch.sh'";
    private readonly TempDirectoryFixture _fixture = new("steam");
    private string _home => _fixture.Root;

    private const string VdfWithApp = """
        "UserLocalConfigStore"
        {
        	"Software"
        	{
        		"Valve"
        		{
        			"Steam"
        			{
        				"apps"
        				{
        					"1091500"
        					{
        						"LaunchOptions"		"-dx12"
        					}
        				}
        			}
        		}
        	}
        }
        """;

    private const string VdfWithoutApp = """
        "UserLocalConfigStore"
        {
        	"Software"
        	{
        		"Valve"
        		{
        			"Steam"
        			{
        				"apps"
        				{
        				}
        			}
        		}
        	}
        }
        """;

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void TryAddLauncher_UpdatesEveryAccountThatHasTheGameAndCreatesBackup()
    {
        var first = WriteConfig(1, VdfWithApp);
        var second = WriteConfig(2, VdfWithApp);

        var ok = SteamLaunchOptionsService.TryAddLauncher(AppId, Launcher, null, _home, out var options);

        Assert.True(ok);
        Assert.Equal($"{Launcher} %command% -dx12", options);
        foreach (var file in new[] { first, second })
        {
            Assert.Equal(options, SteamLaunchOptionsService.GetLaunchOptions(File.ReadAllText(file), AppId));
            Assert.True(File.Exists(file + ".optiscaler-client.bak"));
            Assert.False(File.Exists(file + ".optiscaler-client.tmp"));
        }
    }

    [Fact]
    public void TryRemoveLauncher_RestoresOriginalOptionsWithoutTouchingOtherValues()
    {
        var file = WriteConfig(1, VdfWithApp);
        Assert.True(SteamLaunchOptionsService.TryAddLauncher(AppId, Launcher, null, _home, out _));

        var ok = SteamLaunchOptionsService.TryRemoveLauncher(AppId, _home, out var options);

        Assert.True(ok);
        Assert.Equal("%command% -dx12", options);
        Assert.Contains("\"LaunchOptions\"\t\t\"%command% -dx12\"", File.ReadAllText(file));

        // Idempotent: removing again writes nothing and still reports success.
        Assert.True(SteamLaunchOptionsService.TryRemoveLauncher(AppId, _home, out var again));
        Assert.Equal("%command% -dx12", again);
    }

    [Fact]
    public void TryAddLauncher_UsesMostRecentConfigWhenNoAccountListsTheGame()
    {
        var clock = DeterministicClock.Frozen();
        var older = WriteConfig(1, VdfWithoutApp, clock.Offset(TimeSpan.FromDays(-2)));
        var recent = WriteConfig(2, VdfWithoutApp, clock.Offset(TimeSpan.FromDays(-1)));

        var ok = SteamLaunchOptionsService.TryAddLauncher(AppId, Launcher, null, _home, out var options);

        Assert.True(ok);
        Assert.Equal($"{Launcher} %command%", options);
        Assert.Equal(options, SteamLaunchOptionsService.GetLaunchOptions(File.ReadAllText(recent), AppId));
        Assert.Null(SteamLaunchOptionsService.GetLaunchOptions(File.ReadAllText(older), AppId));
    }

    [Fact]
    public void TryAddLauncher_ReturnsFalseWhenThereIsNoSteamConfig()
    {
        Assert.False(SteamLaunchOptionsService.TryAddLauncher(AppId, Launcher, null, _home, out var options));
        Assert.Equal("", options);
    }

    [Fact]
    public void GetLaunchOptions_ToleratesCommentsUnquotedTokensAndNestedBlocks()
    {
        const string vdf = """
            "UserLocalConfigStore"
            {
            	// Steam sometimes writes comments and bare tokens
            	"Software"
            	{
            		"Valve"
            		{
            			"Steam"
            			{
            				"apps"
            				{
            					"1091500"
            					{
            						"misc"
            						{
            							"Unquoted"	123
            						}
            						"LastPlayed"	123
            						"LaunchOptions"		"-dx11"
            					}
            				}
            			}
            		}
            	}
            }
            """;

        Assert.Equal("-dx11", SteamLaunchOptionsService.GetLaunchOptions(vdf, AppId));
        var updated = SteamLaunchOptionsService.SetLaunchOptions(vdf, AppId, "-dx12");
        Assert.NotNull(updated);
        Assert.Equal("-dx12", SteamLaunchOptionsService.GetLaunchOptions(updated!, AppId));
        Assert.Contains("\"Unquoted\"", updated);
    }

    [Fact]
    public void GetLaunchOptions_UnbalancedVdfReturnsNullInsteadOfThrowing()
    {
        const string vdf = """
            "UserLocalConfigStore"
            {
            	"Software"
            	{
            		"Valve"
            		{
            			"Steam"
            			{
            				"apps"
            				{
            					"1091500"
            					{
            						"LastPlayed"	"1"
            """;

        Assert.Null(SteamLaunchOptionsService.GetLaunchOptions(vdf, AppId));
        // Best-effort edit on a malformed file must not throw, even though it cannot guarantee a
        // well-formed result.
        Assert.NotNull(SteamLaunchOptionsService.SetLaunchOptions(vdf, AppId, "x"));
    }

    [Fact]
    public void IsSteamRunning_ProbeBranches()
    {
        Assert.True(SteamLaunchOptionsService.IsSteamRunning(_ => 1));
        Assert.False(SteamLaunchOptionsService.IsSteamRunning(_ => 0));
        Assert.False(SteamLaunchOptionsService.IsSteamRunning(_ => throw new InvalidOperationException("no process api")));
    }

    private string WriteConfig(int accountId, string vdf, DateTime? lastWrite = null)
    {
        var dir = Path.Combine(_home, ".local/share/Steam", "userdata", accountId.ToString(), "config");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "localconfig.vdf");
        File.WriteAllText(file, vdf);
        if (lastWrite.HasValue) File.SetLastWriteTimeUtc(file, lastWrite.Value);
        return file;
    }
}
