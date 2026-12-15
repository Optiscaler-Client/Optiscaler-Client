using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>
/// The Linux NR launcher edits Steam's localconfig.vdf. A bad edit corrupts Steam config or
/// silently drops the user's own launch options, so the pure VDF/token transforms are tested here.
/// </summary>
public sealed class SteamLaunchOptionsServiceTests
{
    private const string Launcher = "'/home/me/.local/share/Steam/dlssnr-linux/launch.sh'";

    private const string Vdf = """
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
						"LastPlayed"		"123"
					}
					"other"
					{
						"Foo"		"bar"
					}
				}
			}
		}
	}
}
""";

    [Fact]
    public void AddLauncher_InsertsBeforeCommandAndKeepsUserArguments()
    {
        const string current = "gamemoderun -foo %command% --windowed";

        var added = SteamLaunchOptionsService.AddLauncher(current, Launcher);

        Assert.Equal($"gamemoderun -foo {Launcher} %command% --windowed", added);
        Assert.Equal(current, SteamLaunchOptionsService.RemoveLauncher(added));
    }

    [Fact]
    public void AddLauncher_ReplacesPreviousManagedWrapperInsteadOfStacking()
    {
        var once = SteamLaunchOptionsService.AddLauncher("%command%", Launcher);
        var twice = SteamLaunchOptionsService.AddLauncher(once, Launcher);

        Assert.Equal(once, twice);
        Assert.Equal("", SteamLaunchOptionsService.RemoveLauncher(twice));
    }

    [Fact]
    public void AddLauncher_PreservesUserDllOverridesAndSplitsThemBackOut()
    {
        const string current = "WINEDLLOVERRIDES=\"dxgi=n,b\" %command%";

        var added = SteamLaunchOptionsService.AddLauncher(current, Launcher, "OptiScaler.dll");

        Assert.Equal(
            $"DLSSNR_SWAPCHAIN_QUEUE=1 WINEDLLOVERRIDES=\"dxgi=n,b;OptiScaler=n,b\" {Launcher} %command%",
            added);
        Assert.Equal(current, SteamLaunchOptionsService.RemoveLauncher(added));
    }

    [Fact]
    public void AddLauncher_AppendsCommandWhenUserOptionsHaveNoCommandToken()
    {
        var added = SteamLaunchOptionsService.AddLauncher("-dx12", Launcher);
        Assert.Equal($"{Launcher} %command% -dx12", added);
    }

    [Fact]
    public void RemoveLauncher_HandlesQuotedAndUnquotedWrappers()
    {
        Assert.Equal("", SteamLaunchOptionsService.RemoveLauncher($"{Launcher} %command%"));
        Assert.Equal("", SteamLaunchOptionsService.RemoveLauncher($"{Launcher}%command%"));
        // An unrelated launcher is the user's own setting and must be left untouched.
        const string other = "\"/some/other/dir/launch.sh\" %command%";
        Assert.Equal(other, SteamLaunchOptionsService.RemoveLauncher(other));
    }

    [Fact]
    public void ExtractLauncher_ReturnsOnlyManagedWrappers()
    {
        var options = $"env VAR=1 {Launcher} %command%";
        Assert.Equal(Launcher, SteamLaunchOptionsService.ExtractLauncher(options));
        Assert.Null(SteamLaunchOptionsService.ExtractLauncher("'/other/launch.sh' %command%"));
        Assert.Null(SteamLaunchOptionsService.ExtractLauncher(null));
    }

    [Fact]
    public void SetLaunchOptions_UpdatesOnlyTheTargetAppKey()
    {
        var updated = SteamLaunchOptionsService.SetLaunchOptions(Vdf, "1091500", "-windowed");

        Assert.NotNull(updated);
        Assert.Equal("-windowed", SteamLaunchOptionsService.GetLaunchOptions(updated!, "1091500"));
        Assert.Contains("\"LastPlayed\"\t\t\"123\"", updated);
        Assert.Contains("\"other\"", updated);
        Assert.Equal("-dx12", SteamLaunchOptionsService.GetLaunchOptions(Vdf, "1091500"));
    }

    [Fact]
    public void SetLaunchOptions_AddsMissingAppBlockAndEscapesQuotes()
    {
        const string value = "WINEDLLOVERRIDES=\"dxgi=n,b\" '/tmp/my \"dir\"/launch.sh' %command%";

        var updated = SteamLaunchOptionsService.SetLaunchOptions(Vdf, "999999", value);

        Assert.NotNull(updated);
        Assert.Equal(value, SteamLaunchOptionsService.GetLaunchOptions(updated!, "999999"));
        Assert.Equal("-dx12", SteamLaunchOptionsService.GetLaunchOptions(updated!, "1091500"));
        Assert.Equal("-dx12", SteamLaunchOptionsService.GetLaunchOptions(Vdf, "1091500"));
    }

    [Fact]
    public void SetLaunchOptions_ReturnsNullWhenThereIsNoAppsSection()
    {
        Assert.Null(SteamLaunchOptionsService.SetLaunchOptions("\"root\"\n{\n}\n", "1091500", "x"));
        Assert.Null(SteamLaunchOptionsService.GetLaunchOptions("\"root\"\n{\n}\n", "1091500"));
    }
}
