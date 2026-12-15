using System.Text.Json;
using FluentAssertions;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Coverage for FSR detection in <see cref="GameAnalyzerService.AnalyzeGame"/> and for
/// <see cref="Game.HasAntiCheat"/>.
///
/// FSR: upscaler DLLs report the FSR version itself (4.0.3.0) while SDK-level ones such as the
/// loader report an unrelated SDK build (2.1.0.x). Comparing both by number let a game-owned loader
/// outrank the upscaler OptiScaler had just replaced (Death Stranding 2: native FSR 4.0.3 -> OptiScaler
/// 4.1.1 showed a plain native "4.1 (2.1.0.0)" badge). Real PE files are needed for a version
/// resource, so these tests copy two assemblies from the test output folder under FSR DLL names:
/// <see cref="_lowVersion"/> plays the upscaler, <see cref="_highVersion"/> the numerically higher loader.
/// </summary>
[Trait("OS", "Shared")]
public sealed class GameAnalyzerFsrDetectionTests : IDisposable
{
    private const string Upscaler = "amd_fidelityfx_upscaler_dx12.dll";
    private const string Loader = "amd_fidelityfx_loader_dx12.dll";

    private static readonly Lazy<(string LowPath, string LowVersion, string HighPath, string HighVersion)> VersionedDlls =
        new(PickVersionedDlls);

    private readonly string _gameDir;
    private readonly string _lowVersion;
    private readonly string _highVersion;

    public GameAnalyzerFsrDetectionTests()
    {
        _gameDir = Path.Combine(Path.GetTempPath(), $"FsrDetectTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_gameDir);
        _lowVersion = VersionedDlls.Value.LowVersion;
        _highVersion = VersionedDlls.Value.HighVersion;
    }

    public void Dispose()
    {
        GameAnalyzerService.InvalidateCacheForPath(_gameDir);
        if (Directory.Exists(_gameDir))
            Directory.Delete(_gameDir, recursive: true);
    }

    /// <summary>
    /// Two DLLs from the test output folder whose version (as the analyzer reads it) parses and
    /// differs, so the test can control which FSR file is "numerically higher".
    /// </summary>
    private static (string, string, string, string) PickVersionedDlls()
    {
        var candidates = Directory.GetFiles(AppContext.BaseDirectory, "*.dll")
            .Select(path => (Path: path, Raw: GameAnalyzerService.GetFileVersion(path)))
            .Select(c => (c.Path, c.Raw, Parsed: Version.TryParse(c.Raw.Split(' ')[0], out var v) ? v : null))
            .Where(c => c.Parsed != null && c.Parsed != new Version(0, 0, 0, 0))
            .GroupBy(c => c.Parsed)
            .Select(g => g.First())
            .OrderBy(c => c.Parsed)
            .ToList();

        candidates.Should().HaveCountGreaterThan(1, "the test output folder must contain assemblies with different versions");
        var low = candidates.First();
        var high = candidates.Last();
        return (low.Path, low.Raw, high.Path, high.Raw);
    }

    private void PlaceLow(string relativePath) => Copy(VersionedDlls.Value.LowPath, relativePath);

    private void PlaceHigh(string relativePath) => Copy(VersionedDlls.Value.HighPath, relativePath);

    private void Copy(string source, string relativePath)
    {
        var dest = Path.Combine(_gameDir, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        File.Copy(source, dest, overwrite: true);
    }

    private void WriteLocalManifest(Action<InstallationManifest> configure)
    {
        var manifest = new InstallationManifest
        {
            OperationStatus = "committed",
            InstalledGameDirectory = _gameDir,
            OptiscalerVersion = "0.9.4"
        };
        configure(manifest);
        File.WriteAllText(Path.Combine(_gameDir, "optiscaler_manifest.json"), JsonSerializer.Serialize(manifest));
    }

    private Game Analyze()
    {
        var game = new Game { Name = "FsrDetectGame", InstallPath = _gameDir };
        new GameAnalyzerService().AnalyzeGame(game, forceRefresh: true);
        return game;
    }

    // ── FSR upscaler tiering ─────────────────────────────────────────────────────

    [Fact]
    public void NativeUpscalerAndHigherNativeLoader_UpscalerDecides()
    {
        PlaceLow(Upscaler);
        PlaceHigh(Loader);

        var game = Analyze();

        game.FsrVersion.Should().Be(_lowVersion, "the upscaler's version is the FSR version, the loader's is an SDK build");
        Path.GetFileName(game.FsrPath).Should().Be(Upscaler);
        game.FsrIsNative.Should().BeTrue();
    }

    [Fact]
    public void OnlySdkLoader_FallsBackToTheLoader()
    {
        PlaceHigh(Loader);

        var game = Analyze();

        game.FsrVersion.Should().Be(_highVersion);
        Path.GetFileName(game.FsrPath).Should().Be(Loader);
        game.FsrIsNative.Should().BeTrue();
    }

    [Fact]
    public void OptiScalerReplacedUpscaler_NativeLoaderRemains_ReportsOptiScalersUpscaler()
    {
        // Death Stranding 2 after installing OptiScaler 0.9.4.
        PlaceLow(Upscaler);
        PlaceHigh(Loader);
        WriteLocalManifest(m => m.InstalledFiles.Add(Upscaler));

        var game = Analyze();

        game.IsOptiscalerInstalled.Should().BeTrue();
        Path.GetFileName(game.FsrPath).Should().Be(Upscaler);
        game.FsrVersion.Should().Be(_lowVersion);
        game.FsrViaOptiscaler.Should().BeTrue("OptiScaler replaced the game's upscaler");
        game.FsrIsViaOptiscalerOnly.Should().BeTrue("the highlighted badge must show, not the native one");
        game.FsrIsNative.Should().BeFalse();
    }

    [Fact]
    public void UpscalerTrackedOnlyAsCreated_CountsAsOptiScalers()
    {
        PlaceLow(Upscaler);
        WriteLocalManifest(m => m.FilesCreated.Add(new ManifestFileRecord { RelativePath = Upscaler }));

        var game = Analyze();

        game.FsrViaOptiscaler.Should().BeTrue("files the client created are not game-native");
    }

    [Fact]
    public void UpscalerTrackedOnlyAsOverwritten_CountsAsOptiScalers()
    {
        // FSR 4 Swap next to OptiScaler (InjectExtrasDll) only records FilesOverwritten.
        PlaceLow(Upscaler);
        WriteLocalManifest(m => m.FilesOverwritten.Add(new ManifestFileRecord { RelativePath = Upscaler, ExistedBefore = true }));

        var game = Analyze();

        game.FsrViaOptiscaler.Should().BeTrue("the file on disk is the client's copy, the original is in the backup");
    }

    [Fact]
    public void CurrentUpscalerName_BelongsToTheUpscalerTier()
    {
        PlaceLow(Fsr4Int8DllHelper.CurrentFileName);
        PlaceHigh(Loader);

        var game = Analyze();

        Path.GetFileName(game.FsrPath).Should().Be(Fsr4Int8DllHelper.CurrentFileName);
        game.FsrVersion.Should().Be(_lowVersion);
    }

    [Fact]
    public void UnreadableUpscalerVersion_FallsBackToTheSdkTier()
    {
        File.WriteAllText(Path.Combine(_gameDir, Upscaler), "not a PE file");
        PlaceHigh(Loader);

        var game = Analyze();

        Path.GetFileName(game.FsrPath).Should().Be(Loader, "an upscaler without a readable version reports nothing");
    }

    [Fact]
    public void NoFsrFiles_ReportsNoFsr()
    {
        File.WriteAllText(Path.Combine(_gameDir, "game.exe"), "x");

        var game = Analyze();

        game.FsrVersion.Should().BeNull();
        game.FsrViaOptiscaler.Should().BeFalse();
    }

    // ── HasAntiCheat ─────────────────────────────────────────────────────────────

    [Fact]
    public void AntiCheatFileInSubfolder_SetsHasAntiCheat()
    {
        Directory.CreateDirectory(Path.Combine(_gameDir, "EasyAntiCheat"));
        File.WriteAllText(Path.Combine(_gameDir, "EasyAntiCheat", "EasyAntiCheat_EOS.exe"), "x");

        Analyze().HasAntiCheat.Should().BeTrue();
    }

    [Fact]
    public void AntiCheatDeclaredInSteamScript_SetsHasAntiCheat()
    {
        File.WriteAllText(Path.Combine(_gameDir, "steam_install.vdf"), "\"Install Denuvo Anti-Cheat\"");

        Analyze().HasAntiCheat.Should().BeTrue();
    }

    [Fact]
    public void CleanGame_HasNoAntiCheat()
    {
        File.WriteAllText(Path.Combine(_gameDir, "game.exe"), "x");

        Analyze().HasAntiCheat.Should().BeFalse();
    }

    [Fact]
    public void AntiCheatRemoved_ReanalysisClearsTheFlag()
    {
        var eac = Path.Combine(_gameDir, "start_protected_game.exe");
        File.WriteAllText(eac, "x");
        var game = new Game { Name = "FsrDetectGame", InstallPath = _gameDir };
        var analyzer = new GameAnalyzerService();

        analyzer.AnalyzeGame(game, forceRefresh: true);
        game.HasAntiCheat.Should().BeTrue();

        File.Delete(eac);
        analyzer.AnalyzeGame(game, forceRefresh: true);

        game.HasAntiCheat.Should().BeFalse("a stale flag would keep the warning badge on a game that no longer needs it");
    }

    [Fact]
    public void CachedAnalysis_KeepsHasAntiCheat()
    {
        File.WriteAllText(Path.Combine(_gameDir, "start_protected_game.exe"), "x");
        new GameAnalyzerService().AnalyzeGame(new Game { Name = "FsrDetectGame", InstallPath = _gameDir }, forceRefresh: true);

        // A second game object served from the analysis cache (folder unchanged).
        var fromCache = new Game { Name = "FsrDetectGame", InstallPath = _gameDir };
        new GameAnalyzerService().AnalyzeGame(fromCache);

        fromCache.HasAntiCheat.Should().BeTrue("the flag must survive the analysis cache, or the badge disappears on restart");
    }
}
