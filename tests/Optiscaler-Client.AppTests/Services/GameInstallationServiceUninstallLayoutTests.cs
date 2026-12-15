using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Regression coverage for the "Uninstall reports success but changes nothing" bug.
///
/// OptiScaler does not always land in the game root. For Cyberpunk 2077 it goes into
/// <c>bin\x64</c>, which is neither <c>Game.InstallPath</c> nor one of the Unreal Engine
/// subfolders <c>DetectCorrectInstallDirectory</c> knows about — and <c>Game.ExecutablePath</c>
/// can be empty, as it is for a Steam entry scanned without an executable. Uninstall then
/// resolved the game root as its working directory, found no OptiScaler files there, deleted
/// nothing, threw nothing, and the caller showed "uninstalled successfully".
///
/// Two independent resolution paths have to hold for that not to happen again:
///   1. a backup keyed on the install directory (how pre-<c>6b80d64</c> clients wrote it) is
///      still found from the game root, via BackupStoreService.FindBackupDirUnder;
///   2. with no manifest at all, the last-resort directory guess uses the same resolver the
///      install used, not the UE-only one.
///
/// Same fixture shape as the other GameInstallationService tests: temp directories,
/// <c>overrideGameDir</c> in place of real game detection, no network.
/// </summary>
[Trait("OS", "Shared")]
public sealed class GameInstallationServiceUninstallLayoutTests : IDisposable
{
    private static readonly byte[] OriginalDxgiBytes = [9, 9, 9, 9];

    private readonly BackupStoreService _store = new();
    private readonly string _root;
    private readonly string _gameRoot;
    private readonly string _installDir;
    private readonly string _cache;
    private readonly Game _game;

    public GameInstallationServiceUninstallLayoutTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"UninstallLayoutTest_{Guid.NewGuid():N}");
        _gameRoot = Path.Combine(_root, "Cyberpunk 2077");
        _installDir = Path.Combine(_gameRoot, "bin", "x64");
        _cache = Path.Combine(_root, "cache");

        Directory.CreateDirectory(_installDir);
        Directory.CreateDirectory(_cache);

        File.WriteAllBytes(Path.Combine(_cache, "OptiScaler.dll"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(_cache, "OptiScaler.ini"), "[Render]\r\nUpscalerBackend=fsr\r\n");

        // The game's own files, which the install overwrites and the uninstall must put back.
        File.WriteAllBytes(Path.Combine(_installDir, "dxgi.dll"), OriginalDxgiBytes);
        File.WriteAllBytes(Path.Combine(_installDir, "Cyberpunk 2077.exe"), [0]);

        // ExecutablePath deliberately left empty: that is the state that leaves the game root as
        // the only thing uninstall has to work from.
        _game = new Game { Name = "Cyberpunk 2077", InstallPath = _gameRoot, ExecutablePath = "" };
    }

    public void Dispose()
    {
        foreach (var key in new[] { _gameRoot, _installDir })
        {
            try
            {
                var dir = _store.GetBackupRoot(key);
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            catch { /* best-effort cleanup */ }
        }

        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch { /* best-effort cleanup */ }
    }

    private void Install()
    {
        new GameInstallationService().InstallOptiScaler(
            _game, _cache, "dxgi.dll", optiscalerVersion: "0.9.0", overrideGameDir: _installDir);
    }

    private string InstalledIniPath => Path.Combine(_installDir, "OptiScaler.ini");

    /// <summary>Re-keys the store entry from the game root onto the install directory, which is how
    /// clients before commit 6b80d64 ("Install and uninstall storeKey fix") wrote it — and how the
    /// entry that exposed this bug in the wild was still stored.</summary>
    private void RekeyBackupToInstallDirLikeLegacyClient()
    {
        var from = _store.GetBackupRoot(_gameRoot);
        var to = _store.GetBackupRoot(_installDir);

        Directory.Exists(from).Should().BeTrue("the install must have written a backup to re-key");
        if (Directory.Exists(to))
            Directory.Delete(to, recursive: true);
        Directory.Move(from, to);
    }

    [Fact]
    public void Install_NonUeSubfolder_WritesOptiScalerIntoThatSubfolderOnly()
    {
        Install();

        File.Exists(InstalledIniPath).Should().BeTrue();
        File.Exists(Path.Combine(_gameRoot, "OptiScaler.ini")).Should().BeFalse(
            "nothing belongs in the game root for this layout");
    }

    [Fact]
    public void Uninstall_NonUeSubfolder_CurrentStoreKey_RemovesFilesAndRestoresOriginals()
    {
        Install();
        File.ReadAllBytes(Path.Combine(_installDir, "dxgi.dll")).Should().NotEqual(OriginalDxgiBytes);

        var result = new GameInstallationService().UninstallOptiScaler(_game);

        result.UsedLegacyFallback.Should().BeFalse("the manifest must have been found");
        File.Exists(InstalledIniPath).Should().BeFalse("OptiScaler.ini must be gone from bin\\x64");
        File.ReadAllBytes(Path.Combine(_installDir, "dxgi.dll")).Should().Equal(OriginalDxgiBytes,
            "the game's own dxgi.dll must be restored from the backup store");
        _game.IsOptiscalerInstalled.Should().BeFalse();
    }

    [Fact]
    public void Uninstall_NonUeSubfolder_LegacyStoreKey_StillResolvesBackupFromGameRoot()
    {
        // This is the exact shape that silently did nothing: the key is bin\x64, the caller only
        // knows the game root, and no ExecutablePath narrows it down.
        Install();
        RekeyBackupToInstallDirLikeLegacyClient();

        _store.HasValidBackup(_gameRoot).Should().BeFalse(
            "precondition: the root key must not resolve, or the test proves nothing");

        var result = new GameInstallationService().UninstallOptiScaler(_game);

        result.UsedLegacyFallback.Should().BeFalse(
            "the reverse lookup must find the manifest instead of falling through to the " +
            "artifact-name sweep");
        File.Exists(InstalledIniPath).Should().BeFalse();
        File.ReadAllBytes(Path.Combine(_installDir, "dxgi.dll")).Should().Equal(OriginalDxgiBytes);
    }

    [Fact]
    public void Uninstall_NonUeSubfolder_NoManifestAtAll_StillCleansTheRealInstallDirectory()
    {
        Install();

        // Drop every trace of the manifest, leaving only the files on disk — a pre-manifest
        // install, or one whose store entry was lost.
        foreach (var key in new[] { _gameRoot, _installDir })
        {
            var dir = _store.GetBackupRoot(key);
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }

        var result = new GameInstallationService().UninstallOptiScaler(_game);

        result.UsedLegacyFallback.Should().BeTrue("there is no manifest left to drive a precise uninstall");
        File.Exists(InstalledIniPath).Should().BeFalse(
            "the last-resort directory guess must reach bin\\x64, not stop at the game root");
    }

    [Theory]
    [InlineData("D3D12_Optiscaler")] // spelling shipped by stable 0.9.x
    [InlineData("D3D12_OptiScaler")] // spelling shipped by nightly
    public void Uninstall_RemovesAKnownDirectoryWhateverItsCasing(string shippedName)
    {
        // Only the second case can actually regress, and only on Linux: NTFS resolves both
        // spellings to the same directory, so on Windows this passes either way. It is kept as a
        // Shared test so Linux CI covers the case-sensitive path.
        Install();
        var dir = Path.Combine(_installDir, shippedName);
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(Path.Combine(dir, "D3D12Core.dll"), [7]);

        new GameInstallationService().UninstallOptiScaler(_game);

        Directory.Exists(dir).Should().BeFalse(
            "a known OptiScaler directory must be removed regardless of how the package spelled it");
    }

    [Fact]
    public void Uninstall_RemovesTheBackupStoreEntry()
    {
        Install();
        _store.HasValidBackup(_gameRoot).Should().BeTrue();

        new GameInstallationService().UninstallOptiScaler(_game);

        _store.HasValidBackup(_gameRoot).Should().BeFalse(
            "a stale committed manifest would make the next scan report OptiScaler as installed");
    }
}
