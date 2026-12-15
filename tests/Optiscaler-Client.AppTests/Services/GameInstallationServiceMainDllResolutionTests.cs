using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Regression coverage for "the game crashes before it opens after installing".
///
/// <c>InstallOptiScaler</c> picks one file out of the downloaded package to copy over as the
/// injection DLL. That choice used to be "the first cache file whose name is in _criticalFiles",
/// and _criticalFiles — a watch list built for a different purpose — also contains third-party
/// runtimes OptiScaler ships *alongside* its own DLL. Because the cache is enumerated
/// alphabetically, <c>libxess.dll</c> was reached before <c>OptiScaler.dll</c> in every 0.9.x
/// package, so the game got the XeSS SDK installed as its <c>dxgi.dll</c> (no DXGI exports →
/// the loader fails before a window appears) and never received libxess.dll at all, because the
/// copy loop skipped it as "already handled".
///
/// These tests pin the resolution order itself: canonical name first, legacy name next, a
/// pre-renamed proxy DLL only as a last resort — never a bundled runtime.
/// </summary>
[Trait("OS", "Shared")]
public sealed class GameInstallationServiceMainDllResolutionTests : IDisposable
{
    private static readonly byte[] OptiScalerBytes = [0x4D, 0x5A, 1, 1];
    private static readonly byte[] XessBytes = [0x4D, 0x5A, 2, 2];
    private static readonly byte[] DlssgBytes = [0x4D, 0x5A, 3, 3];
    private static readonly byte[] NvngxBytes = [0x4D, 0x5A, 4, 4];

    private readonly string _root;
    private readonly string _gameDir;
    private readonly string _cache;
    private readonly Game _game;

    public GameInstallationServiceMainDllResolutionTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"MainDllResolution_{Guid.NewGuid():N}");
        _gameDir = Path.Combine(_root, "Game");
        _cache = Path.Combine(_root, "cache");

        Directory.CreateDirectory(_gameDir);
        Directory.CreateDirectory(_cache);

        File.WriteAllText(Path.Combine(_cache, "OptiScaler.ini"), "[Render]\r\nUpscalerBackend=fsr\r\n");

        _game = new Game { Name = "TestGame", InstallPath = _gameDir, ExecutablePath = Path.Combine(_gameDir, "game.exe") };
    }

    public void Dispose()
    {
        try
        {
            var dir = new BackupStoreService().GetBackupRoot(_gameDir);
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch { /* best-effort cleanup */ }

        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch { /* best-effort cleanup */ }
    }

    private void SeedCacheFile(string name, byte[] bytes) =>
        File.WriteAllBytes(Path.Combine(_cache, name), bytes);

    private void Install(string injectionDll = "dxgi.dll") =>
        new GameInstallationService().InstallOptiScaler(
            _game, _cache, injectionDll, optiscalerVersion: "0.9.4", overrideGameDir: _gameDir);

    private byte[] Installed(string name) => File.ReadAllBytes(Path.Combine(_gameDir, name));

    [Fact]
    public void Install_PackageBundlingLibxess_UsesOptiScalerDllAsTheInjectionDll()
    {
        // The real 0.9.x package shape: libxess.dll sorts before OptiScaler.dll.
        SeedCacheFile("libxess.dll", XessBytes);
        SeedCacheFile("OptiScaler.dll", OptiScalerBytes);

        Install();

        Installed("dxgi.dll").Should().Equal(OptiScalerBytes,
            "installing the XeSS SDK as dxgi.dll makes the game fail to start");
    }

    [Fact]
    public void Install_PackageBundlingLibxess_StillCopiesLibxessUnderItsOwnName()
    {
        SeedCacheFile("libxess.dll", XessBytes);
        SeedCacheFile("OptiScaler.dll", OptiScalerBytes);

        Install();

        File.Exists(Path.Combine(_gameDir, "libxess.dll")).Should().BeTrue(
            "the copy loop skips whatever was chosen as the main DLL, so a wrong choice also " +
            "silently drops that runtime from the install");
        Installed("libxess.dll").Should().Equal(XessBytes);
    }

    [Fact]
    public void Install_PackageBundlingNvngxDlssg_DoesNotMistakeItForTheMainDll()
    {
        // nvngx_dlssg.dll is NVIDIA's frame-generation runtime, not OptiScaler — and it also
        // sorts before OptiScaler.dll.
        SeedCacheFile("nvngx_dlssg.dll", DlssgBytes);
        SeedCacheFile("OptiScaler.dll", OptiScalerBytes);

        Install();

        Installed("dxgi.dll").Should().Equal(OptiScalerBytes);
        Installed("nvngx_dlssg.dll").Should().Equal(DlssgBytes);
    }

    [Fact]
    public void Install_LegacyPackageWithNvngxOnly_StillResolvesTheMainDll()
    {
        // Pre-0.7 packages shipped the main DLL as nvngx.dll.
        SeedCacheFile("libxess.dll", XessBytes);
        SeedCacheFile("nvngx.dll", NvngxBytes);

        Install();

        Installed("dxgi.dll").Should().Equal(NvngxBytes);
        Installed("libxess.dll").Should().Equal(XessBytes);
    }

    [Fact]
    public void Install_BothOptiScalerDllAndNvngx_PrefersOptiScalerDll()
    {
        SeedCacheFile("nvngx.dll", NvngxBytes);
        SeedCacheFile("OptiScaler.dll", OptiScalerBytes);

        Install();

        Installed("dxgi.dll").Should().Equal(OptiScalerBytes,
            "nvngx.dll is the legacy name and only applies when the canonical one is absent");
    }

    [Fact]
    public void Install_CustomPackagePreRenamedToAProxyName_IsStillAccepted()
    {
        // A custom package that ships only a pre-renamed proxy DLL must keep working.
        SeedCacheFile("winmm.dll", OptiScalerBytes);

        Install(injectionDll: "dxgi.dll");

        Installed("dxgi.dll").Should().Equal(OptiScalerBytes);
    }

    [Fact]
    public void Install_NonDefaultInjectionMethod_StillGetsOptiScalerNotABundledRuntime()
    {
        SeedCacheFile("libxess.dll", XessBytes);
        SeedCacheFile("OptiScaler.dll", OptiScalerBytes);

        Install(injectionDll: "winmm.dll");

        Installed("winmm.dll").Should().Equal(OptiScalerBytes);
        Installed("libxess.dll").Should().Equal(XessBytes);
    }
}
