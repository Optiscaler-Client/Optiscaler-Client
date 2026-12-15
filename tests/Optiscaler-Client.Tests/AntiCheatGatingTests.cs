using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>
/// The FG safety gate used to look only for known anti-cheat DLLs, so a game that declares an
/// anti-cheat in its Steam install script could still be offered frame-generation injection.
/// GameAnalyzerService already reads those scripts; these tests keep the two paths consistent.
/// </summary>
public sealed class AntiCheatGatingTests : IDisposable
{
    private readonly HashSet<string> _tempDirs = new(StringComparer.Ordinal);

    private string NewGameDir()
    {
        var dir = TestAppEnvironment.NewGameDir("anticheat");
        Directory.CreateDirectory(dir);
        _tempDirs.Add(dir);
        return dir;
    }

    public void Dispose()
    {
        foreach (var dir in _tempDirs)
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void DetectCapabilities_DisablesFrameGenerationWhenSteamScriptDeclaresAntiCheat()
    {
        var dir = NewGameDir();
        File.WriteAllText(Path.Combine(dir, "installscript.vdf"),
            "\"Run Process\" \"\" \"install Denuvo Anti-Cheat\"");

        var service = new FrameGenerationConfigurationService();
        var capabilities = service.DetectCapabilities(new Game { Name = "Protected", InstallPath = dir });

        Assert.True(capabilities.IsAntiCheatDetected);
        Assert.Equal(FrameGenerationRoute.Disabled, service.GetRecommendation(capabilities).Route);
    }

    [Fact]
    public void DetectCapabilities_HarmlessSteamScriptDoesNotTriggerTheGate()
    {
        var dir = NewGameDir();
        File.WriteAllText(Path.Combine(dir, "installscript.vdf"),
            "\"Run Process\" \"\" \"install optional DLC\"");

        var capabilities = new FrameGenerationConfigurationService()
            .DetectCapabilities(new Game { Name = "Clean", InstallPath = dir });

        Assert.False(capabilities.IsAntiCheatDetected);
    }

    [Fact]
    public void DetectCapabilities_CacheIsInvalidatedWhenAnExistingScriptChanges()
    {
        var dir = NewGameDir();
        var script = Path.Combine(dir, "installscript.vdf");
        File.WriteAllText(script, "\"Run Process\" \"\" \"install optional DLC\"");
        var service = new FrameGenerationConfigurationService();
        var game = new Game { Name = "Changed", InstallPath = dir };

        Assert.False(service.DetectCapabilities(game).IsAntiCheatDetected);

        File.WriteAllText(script, "Install BattlEye anti-cheat");
        // Must be newer than the cache entry written by the first call, which uses wall-clock
        // time. A far-future frozen value keeps the assertion deterministic.
        File.SetLastWriteTimeUtc(script,
            new DeterministicClock(new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc)).UtcNow);

        Assert.True(service.DetectCapabilities(game).IsAntiCheatDetected);
    }
}
