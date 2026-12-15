using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

public class ExclusionServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "optic-exclusion-tests-" + Guid.NewGuid().ToString("N"));

    private string ConfigPath => Path.Combine(_root, "config.json");

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private ExclusionService Load(string json)
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(ConfigPath, json);
        return new ExclusionService(ConfigPath);
    }

    private static Game Game(string name, string installPath) =>
        new() { Name = name, InstallPath = installPath };

    [Fact]
    public void MissingConfig_UsesDefaultExclusions()
    {
        var service = new ExclusionService(Path.Combine(_root, "missing.json"));

        Assert.Equal(5, service.Exclusions.Count);
        Assert.True(service.IsExcluded(Game("Wallpaper Engine", "/games/wallpaper_engine")));
        Assert.True(service.IsExcluded(Game("SteamVR", "/steamapps/common/SteamVR")));
    }

    [Fact]
    public void MalformedConfig_UsesDefaultExclusions()
    {
        var service = Load("{ not valid json");

        Assert.Equal(5, service.Exclusions.Count);
        Assert.True(service.IsExcluded(Game("Proton", "/steamapps/common/Proton 9.0")));
    }

    [Fact]
    public void ConfigWithoutScanExclusions_UsesDefaultExclusions()
    {
        var service = Load("""{"OtherSetting": true}""");

        Assert.Equal(5, service.Exclusions.Count);
    }

    [Fact]
    public void NameAndPathSegmentRules_MatchCaseInsensitively()
    {
        var service = Load("""
            {"ScanExclusions":[
              {"Name":"My Game","PathSegment":""},
              {"Name":"","PathSegment":"special_dir"}
            ]}
            """);

        Assert.True(service.IsExcluded(Game("my game", "/games/other")));
        Assert.True(service.IsExcluded(Game("Unrelated", "/GAMES/SPECIAL_DIR/bin")));
        Assert.False(service.IsExcluded(Game("Other Game", "/games/other")));
    }

    [Fact]
    public void PathRegex_IsCaseInsensitiveAndInvalidPatternsAreSkipped()
    {
        var service = Load("""
            {"ScanExclusions":[
              {"Name":"","PathSegment":"","PathRegex":"[/\\\\]Proton[ \\-]"},
              {"Name":"","PathSegment":"","PathRegex":"[unclosed"}
            ]}
            """);

        Assert.True(service.IsExcluded(Game("Unknown", "/steamapps/common/Proton-9.0")));
        Assert.True(service.IsExcluded(Game("Unknown", "/steamapps/common/proton 8.0")));
        Assert.False(service.IsExcluded(Game("Unknown", "/steamapps/common/MyGame")));
    }

    [Fact]
    public void NonArrayOrNullScanExclusions_FallBackToDefaults()
    {
        Assert.Equal(5, Load("""{"ScanExclusions":null}""").Exclusions.Count);
        Assert.Equal(5, Load("""{"ScanExclusions":{"Name":"Wallpaper Engine"}}""").Exclusions.Count);
    }

    [Fact]
    public void RulesWithMissingFields_AreSafeAndUseOnlyThePresentField()
    {
        var service = Load("""
            {"ScanExclusions":[
              {"Name":"OnlyName"},
              {"PathSegment":"only_path"},
              {}
            ]}
            """);

        Assert.Equal(3, service.Exclusions.Count);
        Assert.True(service.IsExcluded(Game("onlyname", "/games/unrelated")));
        Assert.False(service.IsExcluded(Game("Other", "/games/unrelated")));
        Assert.True(service.IsExcluded(Game("Other", "/games/only_path/bin")));
        Assert.False(service.IsExcluded(Game("Other", "/games/unrelated")));
    }

    [Fact]
    public void EmptyRules_DoNotExcludeAnything()
    {
        var service = Load("""
            {"ScanExclusions":[{"Name":"","PathSegment":"","PathRegex":""}]}
            """);

        Assert.Single(service.Exclusions);
        Assert.False(service.IsExcluded(Game("Any Game", "/games/any")));
    }
}
