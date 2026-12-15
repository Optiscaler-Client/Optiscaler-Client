using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Regression coverage for "the mod installed itself without anyone pressing anything".
///
/// The wizard has no "I'm done" button — it polls once a second for danielblnc's weights file and
/// treats its presence as proof the install finished. That check used to be a bare File.Exists, so
/// a weights file left behind by an earlier install (or by a run this app gave up on and never
/// cleaned up) satisfied the very first poll: the window closed a second after opening and recorded
/// an install nobody had performed, under whichever version happened to be selected.
///
/// Also covers the cleanup side — the same abandoned runs are what leave a game folder full of
/// untracked mod files.
/// </summary>
[Trait("OS", "Shared")]
public sealed class DlssNrOnAmdServiceTests : IDisposable
{
    private const string WeightsFileName = "dlssnr_on_amd_weights.bin";

    private readonly DlssNrOnAmdService _service = new();
    private readonly string _root;
    private readonly string _gameDir;
    private readonly Game _game;

    public DlssNrOnAmdServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"DlssNrTest_{Guid.NewGuid():N}");
        _gameDir = Path.Combine(_root, "Game");
        Directory.CreateDirectory(_gameDir);

        _game = new Game { Name = "TestGame", InstallPath = _gameDir, ExecutablePath = Path.Combine(_gameDir, "game.exe") };
    }

    public void Dispose()
    {
        try
        {
            var dir = new BackupStoreService().GetBackupRoot(_gameDir + "::dlssnr");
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

    private string WeightsPath => Path.Combine(_gameDir, WeightsFileName);

    private void WriteWeights(string content = "weights")
        => File.WriteAllText(WeightsPath, content);

    [Fact]
    public void TryFinishInstall_NoWeightsAtAll_Fails()
    {
        var session = _service.BeginInstallSession(_gameDir);

        _service.TryFinishInstall(session, _game, "0.3.1", isModeB: false).Should().BeFalse();
        _game.IsDlssNrOnAmdInstalled.Should().BeFalse();
    }

    [Fact]
    public void TryFinishInstall_WeightsWrittenDuringTheSession_Succeeds()
    {
        var session = _service.BeginInstallSession(_gameDir);
        WriteWeights();

        _service.TryFinishInstall(session, _game, "0.3.1", isModeB: false).Should().BeTrue();
        _game.IsDlssNrOnAmdInstalled.Should().BeTrue();
        _game.DlssNrOnAmdVersion.Should().Be("0.3.1");
        _game.InstalledDlssNrOnAmdMode.Should().Be("daniel-only");
    }

    [Fact]
    public void TryFinishInstall_WeightsAlreadyThereWhenTheSessionStarted_Fails()
    {
        // The exact shape of the bug: a leftover weights file from an earlier run.
        WriteWeights("stale weights from a previous install");
        var session = _service.BeginInstallSession(_gameDir);

        _service.TryFinishInstall(session, _game, "0.2.0", isModeB: false).Should().BeFalse(
            "a file that predates this run proves nothing about it");
        _game.IsDlssNrOnAmdInstalled.Should().BeFalse(
            "recording an install that never ran also records the wrong version");
    }

    [Fact]
    public void TryFinishInstall_StaleWeightsThenRewrittenByTheInstaller_Succeeds()
    {
        // Reinstalling over an existing install must still work: the installer rewrites the file,
        // which changes its size and timestamp.
        WriteWeights("old");
        var session = _service.BeginInstallSession(_gameDir);
        WriteWeights("new weights, different length");
        File.SetLastWriteTimeUtc(WeightsPath, DateTime.UtcNow.AddSeconds(5));

        _service.TryFinishInstall(session, _game, "0.3.1", isModeB: false).Should().BeTrue();
        _game.IsDlssNrOnAmdInstalled.Should().BeTrue();
    }

    [Fact]
    public void TryFinishInstall_ModeB_RecordsTheCombinedMode()
    {
        var session = _service.BeginInstallSession(_gameDir);
        WriteWeights();

        _service.TryFinishInstall(session, _game, "0.3.1", isModeB: true).Should().BeTrue();
        _game.InstalledDlssNrOnAmdMode.Should().Be("daniel-and-opti");
    }

    [Fact]
    public void SweepRuntimeArtifacts_RemovesTheModsUntrackedLeftovers()
    {
        // Everything an abandoned install or a few "Dump next frame" presses leave behind.
        foreach (var name in new[]
                 {
                     "dlssnr_on_amd.log", "dlssnr_on_amd.ini", WeightsFileName,
                     "dlssnr_in431.raw", "dlssnr_out431.raw", "dlssnr_outraw431.raw", "dlssnr_hist431.raw",
                 })
        {
            File.WriteAllText(Path.Combine(_gameDir, name), "x");
        }

        DlssNrOnAmdService.SweepRuntimeArtifacts(_gameDir);

        Directory.GetFiles(_gameDir).Should().BeEmpty("none of these are ever the game's own files");
    }

    [Fact]
    public void SweepRuntimeArtifacts_LeavesGameFilesAlone()
    {
        File.WriteAllText(Path.Combine(_gameDir, "game.exe"), "x");
        File.WriteAllText(Path.Combine(_gameDir, "dxgi.dll"), "x");
        File.WriteAllText(Path.Combine(_gameDir, "settings.raw"), "x");

        DlssNrOnAmdService.SweepRuntimeArtifacts(_gameDir);

        File.Exists(Path.Combine(_gameDir, "game.exe")).Should().BeTrue();
        File.Exists(Path.Combine(_gameDir, "dxgi.dll")).Should().BeTrue();
        File.Exists(Path.Combine(_gameDir, "settings.raw")).Should().BeTrue(
            "the dump glob is dlssnr_*.raw, not every .raw in the folder");
    }

    [Fact]
    public void RestoreFromManifest_WithNoManifest_StillSweepsTheLeftovers()
    {
        // An install that never finished its bookkeeping leaves no manifest — the case that left a
        // real game folder holding the mod's files with nothing tracking them.
        File.WriteAllText(Path.Combine(_gameDir, "dlssnr_on_amd.log"), "x");
        File.WriteAllText(Path.Combine(_gameDir, WeightsFileName), "x");
        File.WriteAllText(Path.Combine(_gameDir, "game.exe"), "x");

        _service.RestoreFromManifest(_gameDir);

        File.Exists(Path.Combine(_gameDir, "dlssnr_on_amd.log")).Should().BeFalse();
        File.Exists(Path.Combine(_gameDir, WeightsFileName)).Should().BeFalse();
        File.Exists(Path.Combine(_gameDir, "game.exe")).Should().BeTrue();
    }
}
