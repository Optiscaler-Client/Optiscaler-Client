using OptiscalerClient.Helpers;
using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Issue #123: uninstalling / updating OptiScaler used to delete the game's whole <c>plugins\</c>
/// folder, wiping other mods that live there (Cyberpunk's Cyber Engine Tweaks). Only our own .asi
/// files may go, and the folder itself only when nothing else is left in it.
/// </summary>
[Trait("OS", "Shared")]
public sealed class GameInstallationServicePluginsDirTests : IDisposable
{
    private readonly string _root;
    private readonly string _gameDir;
    private readonly string _cache;
    private readonly string _asiSource;
    private readonly Game _game;

    public GameInstallationServicePluginsDirTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"PluginsDirTest_{Guid.NewGuid():N}");
        _gameDir = Path.Combine(_root, "Game");
        _cache = Path.Combine(_root, "cache");
        _asiSource = Path.Combine(_root, "asi");

        Directory.CreateDirectory(_gameDir);
        Directory.CreateDirectory(_cache);
        Directory.CreateDirectory(_asiSource);

        File.WriteAllBytes(Path.Combine(_cache, "OptiScaler.dll"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(_cache, "OptiScaler.ini"), "[Render]\r\nUpscalerBackend=fsr\r\n");

        _game = new Game { Name = "TestGame", InstallPath = _gameDir, ExecutablePath = Path.Combine(_gameDir, "game.exe") };
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
        try
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var backupRoot = Path.Combine(appData, "OptiscalerClient", "Backups", GameDirectorySlugHelper.ComputeGameSlug(_gameDir));
            if (Directory.Exists(backupRoot))
                Directory.Delete(backupRoot, recursive: true);
        }
        catch { }
    }

    private string Plugins => Path.Combine(_gameDir, "plugins");

    /// <summary>What Cyber Engine Tweaks leaves in bin\x64\plugins: its loader plus a folder of mods/settings.</summary>
    private (string Asi, string ModFile) CreateCetLikeMod()
    {
        var asi = Path.Combine(Plugins, "cyber_engine_tweaks.asi");
        var modFile = Path.Combine(Plugins, "cyber_engine_tweaks", "mods", "SomeMod", "init.lua");
        Directory.CreateDirectory(Path.GetDirectoryName(modFile)!);
        File.WriteAllText(asi, "cet");
        File.WriteAllText(modFile, "-- user mod settings");
        return (asi, modFile);
    }

    private string AsiSource(string name)
    {
        var path = Path.Combine(_asiSource, name);
        File.WriteAllText(path, name);
        return path;
    }

    private GameInstallationService Install()
    {
        var installer = new GameInstallationService();
        installer.InstallOptiScaler(_game, _cache, "dxgi.dll", optiscalerVersion: "1.0", overrideGameDir: _gameDir);
        return installer;
    }

    [Fact]
    public void Uninstall_KeepsOtherModsInPlugins_RemovesOnlyOurAsi()
    {
        var (cetAsi, cetMod) = CreateCetLikeMod();
        var installer = Install();
        installer.InstallAsiPlugin(_gameDir, AsiSource("OptiPatcher.asi"));
        installer.InstallAsiPlugin(_gameDir, AsiSource("XeFGUnlock.asi"));
        File.Exists(Path.Combine(Plugins, "OptiPatcher.asi")).Should().BeTrue();

        installer.UninstallOptiScaler(_game);

        File.Exists(cetAsi).Should().BeTrue("other mods' plugins must survive uninstall");
        File.Exists(cetMod).Should().BeTrue("CET mods and their settings must survive uninstall");
        File.Exists(Path.Combine(Plugins, "OptiPatcher.asi")).Should().BeFalse();
        File.Exists(Path.Combine(Plugins, "XeFGUnlock.asi")).Should().BeFalse();
        File.Exists(Path.Combine(_gameDir, "OptiScaler.dll")).Should().BeFalse();
    }

    [Fact]
    public void Uninstall_PluginsFolderOnlyHadOurAsi_RemovesFolder()
    {
        var installer = Install();
        installer.InstallAsiPlugin(_gameDir, AsiSource("OptiPatcher.asi"));
        installer.InstallAsiPlugin(_gameDir, AsiSource(AmdNrBridgeService.BridgeAsiFileName));

        installer.UninstallOptiScaler(_game);

        Directory.Exists(Plugins).Should().BeFalse("a plugins folder holding only our files is ours to remove");
    }

    [Fact]
    public void Update_KeepsOtherModsInPlugins()
    {
        var (cetAsi, cetMod) = CreateCetLikeMod();
        var installer = Install();
        installer.InstallAsiPlugin(_gameDir, AsiSource("OptiPatcher.asi"));

        // Reinstalling over a committed install runs the update cleanup of the previous one.
        installer.InstallOptiScaler(_game, _cache, "dxgi.dll", optiscalerVersion: "1.1", overrideGameDir: _gameDir);

        File.Exists(cetAsi).Should().BeTrue("other mods' plugins must survive an OptiScaler update");
        File.Exists(cetMod).Should().BeTrue("CET mods and their settings must survive an OptiScaler update");
        File.Exists(Path.Combine(_gameDir, "OptiScaler.dll")).Should().BeFalse("installed under the injection name");
        File.Exists(Path.Combine(_gameDir, "dxgi.dll")).Should().BeTrue();
    }

    [Fact]
    public void ForceFolderCleanup_KeepsOtherModsInPlugins_RemovesOnlyOurAsi()
    {
        var (cetAsi, cetMod) = CreateCetLikeMod();
        var installer = Install();
        installer.InstallAsiPlugin(_gameDir, AsiSource("OptiPatcher.asi"));

        installer.ForceFolderCleanup(_game);

        File.Exists(cetAsi).Should().BeTrue();
        File.Exists(cetMod).Should().BeTrue();
        File.Exists(Path.Combine(Plugins, "OptiPatcher.asi")).Should().BeFalse();
    }

    [Fact]
    public void Uninstall_NightlyLayout_RemovesOptiScalerFolder_KeepsGamePlugins()
    {
        // Nightly packages ship an OptiScaler\ subfolder; plugins then go to OptiScaler\plugins.
        Directory.CreateDirectory(Path.Combine(_cache, "OptiScaler"));
        File.WriteAllText(Path.Combine(_cache, "OptiScaler", "dep.dll"), "dep");
        var (cetAsi, cetMod) = CreateCetLikeMod();
        var installer = Install();
        installer.InstallAsiPlugin(_gameDir, AsiSource("OptiPatcher.asi"));
        File.Exists(Path.Combine(_gameDir, "OptiScaler", "plugins", "OptiPatcher.asi")).Should().BeTrue();

        installer.UninstallOptiScaler(_game);

        Directory.Exists(Path.Combine(_gameDir, "OptiScaler")).Should().BeFalse();
        File.Exists(cetAsi).Should().BeTrue();
        File.Exists(cetMod).Should().BeTrue();
    }
}
