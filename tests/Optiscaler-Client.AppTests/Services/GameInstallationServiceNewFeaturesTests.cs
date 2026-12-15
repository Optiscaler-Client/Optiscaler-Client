using OptiscalerClient.Helpers;
using System.Globalization;
using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Coverage for the per-game settings added across the dll-swap branch that main never had:
/// DXGI Spoofing, Upscaling Quality, Output Upscaler, the RenoDX addon copy step, and the
/// "preserve an existing manual ReShade before overwriting the injection DLL" safeguard.
///
/// Same fixture shape as <see cref="GameInstallationServiceIniPreservationTests"/> — a temp game
/// dir plus fake cache packages, driven via <c>overrideGameDir</c> — no network, no real game.
/// </summary>
[Trait("OS", "Shared")]
public sealed class GameInstallationServiceNewFeaturesTests : IDisposable
{
    private readonly string _root;
    private readonly string _gameDir;
    private readonly string _cache;
    private readonly Game _game;

    public GameInstallationServiceNewFeaturesTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"NewFeaturesTest_{Guid.NewGuid():N}");
        _gameDir = Path.Combine(_root, "Game");
        _cache = Path.Combine(_root, "cache");

        Directory.CreateDirectory(_gameDir);
        Directory.CreateDirectory(_cache);

        File.WriteAllBytes(Path.Combine(_cache, "OptiScaler.dll"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(_cache, "OptiScaler.ini"),
            "[Render]\r\nUpscalerBackend=fsr\r\n");

        _game = new Game { Name = "TestGame", InstallPath = _gameDir, ExecutablePath = Path.Combine(_gameDir, "game.exe") };
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);

        // InstallOptiScaler also writes to the external backup store under %APPDATA%, keyed by
        // a slug of _gameDir's full path — clean that up too so test runs don't leave residue there.
        try
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var slug = GameDirectorySlugHelper.ComputeGameSlug(_gameDir);
            var backupRoot = Path.Combine(appData, "OptiscalerClient", "Backups", slug);
            if (Directory.Exists(backupRoot))
                Directory.Delete(backupRoot, recursive: true);
        }
        catch
        {
            // Best-effort cleanup only.
        }
    }

    private string ReadInstalledIni() => File.ReadAllText(Path.Combine(_gameDir, "OptiScaler.ini"));

    // ── DXGI Spoofing ────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("auto")]
    [InlineData("true")]
    [InlineData("false")]
    public void InstallOptiScaler_WritesRequestedDxgiSpoofingValue(string spoofingValue)
    {
        var installer = new GameInstallationService();

        installer.InstallOptiScaler(_game, _cache, "dxgi.dll", optiscalerVersion: "1.0",
            overrideGameDir: _gameDir, dxgiSpoofing: spoofingValue);

        var ini = ReadInstalledIni();
        ini.Should().Contain("[Spoofing]");
        ini.Should().Contain($"Dxgi={spoofingValue}");
    }

    // ── Upscaling Quality ────────────────────────────────────────────────────────────────

    [Fact]
    public void ApplyUpscalingQualitySettings_GameControlled_DisablesOverride()
    {
        var installer = new GameInstallationService();
        installer.InstallOptiScaler(_game, _cache, "dxgi.dll", optiscalerVersion: "1.0", overrideGameDir: _gameDir);

        _game.UpscalingQualitySettings = new GameUpscalingQualitySettings { Preset = UpscalingQualityPreset.GameControlled };
        installer.ApplyUpscalingQualitySettings(_game, _gameDir);

        var ini = ReadInstalledIni();
        ini.Should().Contain("UpscaleRatioOverrideEnabled=false");
        ini.Should().Contain("UpscaleRatioOverrideValue=auto");
    }

    [Fact]
    public void ApplyUpscalingQualitySettings_RealPreset_EnablesOverrideWithMatchingRatio()
    {
        var installer = new GameInstallationService();
        installer.InstallOptiScaler(_game, _cache, "dxgi.dll", optiscalerVersion: "1.0", overrideGameDir: _gameDir);

        _game.UpscalingQualitySettings = new GameUpscalingQualitySettings { Preset = UpscalingQualityPreset.Quality };
        installer.ApplyUpscalingQualitySettings(_game, _gameDir);

        var ini = ReadInstalledIni();
        ini.Should().Contain("UpscaleRatioOverrideEnabled=true");
        ini.Should().Contain($"UpscaleRatioOverrideValue={1.5.ToString("0.0#", CultureInfo.InvariantCulture)}");
    }

    [Fact]
    public void ApplyUpscalingQualitySettings_CustomRatioOutsideRange_IsClampedBeforeWriting()
    {
        var installer = new GameInstallationService();
        installer.InstallOptiScaler(_game, _cache, "dxgi.dll", optiscalerVersion: "1.0", overrideGameDir: _gameDir);

        _game.UpscalingQualitySettings = new GameUpscalingQualitySettings { Preset = UpscalingQualityPreset.Custom, CustomRatio = 10.0 };
        installer.ApplyUpscalingQualitySettings(_game, _gameDir);

        var ini = ReadInstalledIni();
        ini.Should().Contain($"UpscaleRatioOverrideValue={3.0.ToString("0.0#", CultureInfo.InvariantCulture)}",
            "CustomRatio must be clamped to [1.0, 3.0] before it reaches the ini, same as GameUpscalingQualitySettings.Ratio does");
    }

    // ── Output Upscaler ──────────────────────────────────────────────────────────────────

    [Fact]
    public void ApplyOutputUpscalerSettings_Fsr3_ForcesUpscalerIndexOne()
    {
        var installer = new GameInstallationService();
        installer.InstallOptiScaler(_game, _cache, "dxgi.dll", optiscalerVersion: "1.0", overrideGameDir: _gameDir);

        _game.OutputUpscalerSettings = new GameOutputUpscalerSettings { Backend = OutputUpscalerBackend.Fsr3 };
        installer.ApplyOutputUpscalerSettings(_game, _gameDir);

        var ini = ReadInstalledIni();
        ini.Should().Contain("Dx11Upscaler=fsr31_12");
        ini.Should().Contain("Dx12Upscaler=fsr31");
        ini.Should().Contain("VulkanUpscaler=fsr31_12");
        ini.Should().Contain("UpscalerIndex=1",
            "FSR 3 must never silently upgrade to FSR4 on RDNA4 — that requires an explicit index pin");
    }

    [Fact]
    public void ApplyOutputUpscalerSettings_Fsr4_LeavesUpscalerIndexOnAuto()
    {
        var installer = new GameInstallationService();
        installer.InstallOptiScaler(_game, _cache, "dxgi.dll", optiscalerVersion: "1.0", overrideGameDir: _gameDir);

        _game.OutputUpscalerSettings = new GameOutputUpscalerSettings { Backend = OutputUpscalerBackend.Fsr4 };
        installer.ApplyOutputUpscalerSettings(_game, _gameDir);

        var ini = ReadInstalledIni();
        ini.Should().Contain("Dx11Upscaler=fsr31_12");
        ini.Should().Contain("UpscalerIndex=auto",
            "FSR4 lets OptiScaler pick FSR4 vs FSR3.1 by GPU instead of pinning an index");
    }

    [Fact]
    public void ApplyOutputUpscalerSettings_XeSS_WritesXessForAllApis()
    {
        var installer = new GameInstallationService();
        installer.InstallOptiScaler(_game, _cache, "dxgi.dll", optiscalerVersion: "1.0", overrideGameDir: _gameDir);

        _game.OutputUpscalerSettings = new GameOutputUpscalerSettings { Backend = OutputUpscalerBackend.XeSS };
        installer.ApplyOutputUpscalerSettings(_game, _gameDir);

        var ini = ReadInstalledIni();
        ini.Should().Contain("Dx11Upscaler=xess");
        ini.Should().Contain("Dx12Upscaler=xess");
        ini.Should().Contain("VulkanUpscaler=xess");
    }

    // ── RenoDX addon ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void InstallOptiScaler_WithRenodxRequested_CopiesAddonAndEnablesLoadReshade()
    {
        var installer = new GameInstallationService();

        var addonPath = Path.Combine(_root, "SomeGame.addon64");
        File.WriteAllBytes(addonPath, [9, 9, 9]);

        installer.InstallOptiScaler(_game, _cache, "dxgi.dll", optiscalerVersion: "1.0",
            overrideGameDir: _gameDir, installRenodx: true, renodxAddonCachePath: addonPath);

        File.Exists(Path.Combine(_gameDir, "SomeGame.addon64")).Should().BeTrue(
            "the RenoDX addon file must be copied into the game folder under its own name");

        var ini = ReadInstalledIni();
        ini.Should().Contain("[Plugins]");
        ini.Should().Contain("LoadReshade=true");
    }

    [Fact]
    public void InstallOptiScaler_WithRenodxRequested_MissingAddonFile_Throws()
    {
        var installer = new GameInstallationService();
        var missingPath = Path.Combine(_root, "does-not-exist.addon64");

        var act = () => installer.InstallOptiScaler(_game, _cache, "dxgi.dll", optiscalerVersion: "1.0",
            overrideGameDir: _gameDir, installRenodx: true, renodxAddonCachePath: missingPath);

        act.Should().Throw<FileNotFoundException>(
                "RenoDX was explicitly requested but has nothing to install — this must not silently continue without it");
    }

    // ── Existing manual ReShade preservation ────────────────────────────────────────────

    [Fact]
    public void InstallOptiScaler_OverExistingReshadeInjectionDll_PreservesItAsReShade64_EvenWithoutRenodx()
    {
        var installer = new GameInstallationService();

        // A real ReShade proxy is a PE (MZ) file whose binary contains the "ReShade" marker
        // LooksLikeReshadeDll checks for — fake just enough of that shape.
        var fakeReshadeBytes = System.Text.Encoding.ASCII.GetBytes("MZ....ReShade....fake-proxy-dll....");
        File.WriteAllBytes(Path.Combine(_gameDir, "dxgi.dll"), fakeReshadeBytes);

        installer.InstallOptiScaler(_game, _cache, "dxgi.dll", optiscalerVersion: "1.0",
            overrideGameDir: _gameDir, installRenodx: false);

        File.Exists(Path.Combine(_gameDir, "ReShade64.dll")).Should().BeTrue(
            "an existing ReShade at the injection DLL name must be preserved before OptiScaler overwrites it, " +
            "regardless of whether RenoDX itself was selected");

        var ini = ReadInstalledIni();
        ini.Should().Contain("LoadReshade=true",
            "the preserved ReShade64.dll is useless unless OptiScaler is told to load it");
    }
}
