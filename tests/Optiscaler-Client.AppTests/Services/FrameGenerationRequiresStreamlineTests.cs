using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Coverage for <see cref="FrameGenerationConfigurationService.RequiresStreamline"/> and the
/// capability detection it depends on.
///
/// This predicate is what every install path uses to decide whether to download the NVIDIA
/// Streamline SDK, so a wrong answer either skips a required runtime or makes an unrelated
/// install wait on a ~230 MB download. It is pure apart from reading the game folder, so it is
/// driven here against temp directories holding nothing but the marker files that matter.
/// </summary>
[Trait("OS", "Shared")]
public sealed class FrameGenerationRequiresStreamlineTests : IDisposable
{
    private readonly string _root;
    private readonly FrameGenerationConfigurationService _service = new();

    public FrameGenerationRequiresStreamlineTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"FgRequiresStreamline_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch { /* best-effort cleanup */ }
    }

    /// <summary>Creates a game folder containing exactly the given marker files.</summary>
    private Game MakeGame(params string[] fileNames)
    {
        var dir = Path.Combine(_root, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        foreach (var name in fileNames)
            File.WriteAllBytes(Path.Combine(dir, name), [0]);

        return new Game { Name = "TestGame", InstallPath = dir, ExecutablePath = Path.Combine(dir, "game.exe") };
    }

    /// <summary>A DX12 game that ships native DLSS Frame Generation.</summary>
    private Game MakeNativeDlssGGame() => MakeGame("nvngx_dlssg.dll", "d3d12.dll");

    [Fact]
    public void DetectCapabilities_NativeDlssGOnDx12_OffersTheStreamlineRoute()
    {
        var caps = _service.DetectCapabilities(MakeNativeDlssGGame());

        caps.HasNativeDlssG.Should().BeTrue();
        caps.IsDirectX12.Should().BeTrue();
        caps.AvailableRoutes.Should().Contain(FrameGenerationRoute.DlssGStreamline,
            "the route must be offered before the Streamline files exist on disk — the install " +
            "pipeline is what downloads them");
    }

    [Fact]
    public void DetectCapabilities_WithoutNativeDlssG_DoesNotOfferTheStreamlineRoute()
    {
        var caps = _service.DetectCapabilities(MakeGame("d3d12.dll"));

        caps.HasNativeDlssG.Should().BeFalse();
        caps.AvailableRoutes.Should().NotContain(FrameGenerationRoute.DlssGStreamline);
    }

    [Fact]
    public void RequiresStreamline_DisabledRoute_IsFalse()
    {
        var game = MakeNativeDlssGGame();
        var caps = _service.DetectCapabilities(game);
        var settings = new GameFrameGenerationSettings { Route = FrameGenerationRoute.Disabled };

        _service.RequiresStreamline(settings, caps).Should().BeFalse(
            "a disabled configuration must never trigger a Streamline download");
    }

    [Fact]
    public void RequiresStreamline_ExplicitStreamlineRoute_IsTrue()
    {
        var game = MakeNativeDlssGGame();
        var caps = _service.DetectCapabilities(game);
        var settings = new GameFrameGenerationSettings
        {
            Route = FrameGenerationRoute.DlssGStreamline,
            Output = FrameGenerationOutput.Auto,
        };

        _service.RequiresStreamline(settings, caps).Should().BeTrue();
    }

    [Fact]
    public void RequiresStreamline_DlssGOutput_IsTrueRegardlessOfRoute()
    {
        var game = MakeNativeDlssGGame();
        var caps = _service.DetectCapabilities(game);
        var settings = new GameFrameGenerationSettings
        {
            Route = FrameGenerationRoute.Auto,
            Output = FrameGenerationOutput.DlssG,
        };

        _service.RequiresStreamline(settings, caps).Should().BeTrue(
            "FGOutput=dlssg needs the runtime DLLs whichever input feeds it");
    }

    [Fact]
    public void RequiresStreamline_AntiCheatDetected_IsFalse()
    {
        // Anti-cheat disables injection entirely, so nothing should be downloaded for it.
        var game = MakeGame("nvngx_dlssg.dll", "d3d12.dll", "EasyAntiCheat_EOS.exe");
        var caps = _service.DetectCapabilities(game);

        caps.IsAntiCheatDetected.Should().BeTrue();

        var settings = new GameFrameGenerationSettings
        {
            Route = FrameGenerationRoute.Auto,
            Output = FrameGenerationOutput.Auto,
        };

        _service.RequiresStreamline(settings, caps).Should().BeFalse();
    }

    [Fact]
    public void RequiresStreamline_NukemRoute_IsFalse()
    {
        // Nukem's dlssg-to-fsr3 uses the game's own bundled Streamline for pacing; it does not
        // need OptiScaler/streamline/ populated. Flipping this to true would add a ~230 MB
        // download to every Nukem install.
        var game = MakeNativeDlssGGame();
        var caps = _service.DetectCapabilities(game);
        var settings = new GameFrameGenerationSettings
        {
            Route = FrameGenerationRoute.Nukem,
            Output = FrameGenerationOutput.Nukem,
        };

        _service.RequiresStreamline(settings, caps).Should().BeFalse();
    }
}
