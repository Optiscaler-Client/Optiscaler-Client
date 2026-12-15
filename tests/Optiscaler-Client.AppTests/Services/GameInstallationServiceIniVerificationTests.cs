using OptiscalerClient.Helpers;
using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Coverage for the post-install OptiScaler.ini check (<see cref="GameInstallationService.VerifyIniSettings"/>
/// / <see cref="GameInstallationService.ReapplyIniSettings"/>) and for the Info-level log the install
/// now enables so Manage can show the FSR version in use. Drives the real installer against a fake
/// downloaded package in temp folders, same approach as <see cref="GameInstallationServiceIniPreservationTests"/>.
/// </summary>
[Trait("OS", "Shared")]
public sealed class GameInstallationServiceIniVerificationTests : IDisposable
{
    private const string TemplateWithLogAuto =
        "[Render]\r\nUpscalerBackend=fsr\r\nWidth=1920\r\n\r\n[Inputs]\r\nDlss=auto\r\n\r\n[Log]\r\nLogToFile=auto\r\nLogLevel=auto\r\n";

    private readonly string _root;
    private readonly string _gameDir;
    private readonly string _cache;
    private readonly Game _game;
    private readonly GameInstallationService _installer = new();

    public GameInstallationServiceIniVerificationTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"IniVerifyTest_{Guid.NewGuid():N}");
        _gameDir = Path.Combine(_root, "Game");
        _cache = Path.Combine(_root, "cache");
        Directory.CreateDirectory(_gameDir);
        Directory.CreateDirectory(_cache);

        File.WriteAllBytes(Path.Combine(_cache, "OptiScaler.dll"), [1, 2, 3]);
        WriteTemplate(TemplateWithLogAuto);

        _game = new Game { Name = "IniVerifyGame", InstallPath = _gameDir, ExecutablePath = Path.Combine(_gameDir, "game.exe") };
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);

        try
        {
            var backupRoot = Path.Combine(AppPaths.GetAppDataRoot(), "Backups", GameDirectorySlugHelper.ComputeGameSlug(_gameDir));
            if (Directory.Exists(backupRoot))
                Directory.Delete(backupRoot, recursive: true);
        }
        catch
        {
            // Best-effort cleanup only.
        }
    }

    private void WriteTemplate(string content) => File.WriteAllText(Path.Combine(_cache, "OptiScaler.ini"), content);

    private string IniPath => Path.Combine(_gameDir, "OptiScaler.ini");

    private string ReadIni() => File.ReadAllText(IniPath);

    private void EditIni(string from, string to)
    {
        var ini = ReadIni();
        ini.Should().Contain(from, "the test edit must target a line the install actually wrote");
        File.WriteAllText(IniPath, ini.Replace(from, to));
    }

    private static OptiScalerProfile Profile(params (string Section, string Key, string Value)[] settings)
    {
        var profile = new OptiScalerProfile { Name = "Verify Test Profile" };
        foreach (var (section, key, value) in settings)
        {
            if (!profile.IniSettings.TryGetValue(section, out var keys))
                profile.IniSettings[section] = keys = new Dictionary<string, string>();
            keys[key] = value;
        }
        return profile;
    }

    private void Install(OptiScalerProfile? profile = null) =>
        _installer.InstallOptiScaler(_game, _cache, "dxgi.dll", optiscalerVersion: "1.0",
            overrideGameDir: _gameDir, profile: profile);

    // ── VerifyIniSettings ────────────────────────────────────────────────────────

    [Fact]
    public void FreshInstallWithProfile_VerificationIsClean()
    {
        Install(Profile(("Render", "UpscalerBackend", "dlss")));

        _installer.VerifyIniSettings(_gameDir).Should().BeEmpty();
    }

    [Fact]
    public void FreshInstallWithoutProfile_VerificationIsClean()
    {
        Install();

        _installer.VerifyIniSettings(_gameDir).Should().BeEmpty();
    }

    [Fact]
    public void ProfileValueChangedAfterInstall_IsReportedWithExpectedAndFound()
    {
        Install(Profile(("Render", "UpscalerBackend", "dlss")));
        EditIni("UpscalerBackend=dlss", "UpscalerBackend=xess");

        _installer.VerifyIniSettings(_gameDir).Should().ContainSingle()
            .Which.Should().Be("[Render] UpscalerBackend: expected dlss, found xess");
    }

    [Fact]
    public void ProfileKeyRemovedAfterInstall_IsReportedAsMissing()
    {
        Install(Profile(("Render", "UpscalerBackend", "dlss")));
        EditIni("UpscalerBackend=dlss", "");

        _installer.VerifyIniSettings(_gameDir).Should().ContainSingle()
            .Which.Should().Be("[Render] UpscalerBackend: expected dlss, found -");
    }

    [Fact]
    public void KeyMovedToAnotherSection_IsReported()
    {
        Install(Profile(("Inputs", "Dlss", "true")));
        EditIni("[Inputs]", "[SomethingElse]");

        _installer.VerifyIniSettings(_gameDir).Should().Contain(line => line.StartsWith("[Inputs] Dlss:"),
            "a key is only honored by OptiScaler inside its own section");
    }

    [Fact]
    public void ValueCasingDifference_IsNotReported()
    {
        Install(Profile(("Inputs", "Dlss", "true")));
        EditIni("Dlss=true", "Dlss=TRUE");

        _installer.VerifyIniSettings(_gameDir).Should().BeEmpty("OptiScaler parses booleans case-insensitively");
    }

    [Fact]
    public void IniDeletedAfterInstall_ReportsEveryExpectedKey()
    {
        Install(Profile(("Render", "UpscalerBackend", "dlss"), ("Inputs", "Dlss", "true")));
        File.Delete(IniPath);

        var mismatches = _installer.VerifyIniSettings(_gameDir);

        mismatches.Should().Contain("[Render] UpscalerBackend: expected dlss, found -");
        mismatches.Should().Contain("[Inputs] Dlss: expected true, found -");
    }

    [Fact]
    public void GameDirNeverInstalledThisSession_ReturnsEmpty()
    {
        var otherDir = Path.Combine(_root, "OtherGame");
        Directory.CreateDirectory(otherDir);
        File.WriteAllText(Path.Combine(otherDir, "OptiScaler.ini"), "[Render]\r\nUpscalerBackend=xess\r\n");

        _installer.VerifyIniSettings(otherDir).Should().BeEmpty("nothing was recorded for a game this session did not install");
    }

    [Fact]
    public void ExpectationsAreSharedAcrossServiceInstances()
    {
        // Quick Install applies FG/quality settings through a second GameInstallationService
        // instance, and the Manage window verifies through yet another one.
        Install(Profile(("Render", "UpscalerBackend", "dlss")));
        EditIni("UpscalerBackend=dlss", "UpscalerBackend=xess");

        new GameInstallationService().VerifyIniSettings(_gameDir).Should().ContainSingle();
    }

    [Fact]
    public void ReinstallWithDifferentProfile_ReplacesPreviousExpectations()
    {
        Install(Profile(("Render", "UpscalerBackend", "dlss")));
        Install(Profile(("Inputs", "Dlss", "true")));

        // The reinstall regenerated the ini from the package template, dropping the first profile's value.
        ReadIni().Should().Contain("UpscalerBackend=fsr");
        _installer.VerifyIniSettings(_gameDir).Should().BeEmpty(
            "the second install did not ask for UpscalerBackend, so the first install's value no longer applies");
    }

    [Fact]
    public void SpoofingPatchTamperedAfterwards_IsReported()
    {
        Install();
        _installer.ApplySpoofingSettings(_game, "false", _gameDir);
        EditIni("Dxgi=false", "Dxgi=true");

        _installer.VerifyIniSettings(_gameDir).Should().Contain("[Spoofing] Dxgi: expected false, found true");
    }

    [Fact]
    public void AsiPluginInstall_DoesNotFlagProfileLoadAsiPluginsValue()
    {
        Install(Profile(("Plugins", "LoadAsiPlugins", "false")));
        var asi = Path.Combine(_root, "OptiPatcher.asi");
        File.WriteAllBytes(asi, [7]);

        _installer.InstallAsiPlugin(_gameDir, asi);

        _installer.VerifyIniSettings(_gameDir).Should().NotContain(line => line.Contains("LoadAsiPlugins"),
            "the plugin install deliberately turns LoadAsiPlugins on over the profile's value");
    }

    // ── ReapplyIniSettings ───────────────────────────────────────────────────────

    [Fact]
    public void Reapply_RestoresChangedValue_AndReturnsClean()
    {
        Install(Profile(("Render", "UpscalerBackend", "dlss")));
        EditIni("UpscalerBackend=dlss", "UpscalerBackend=xess");

        _installer.ReapplyIniSettings(_gameDir).Should().BeEmpty();
        ReadIni().Should().Contain("UpscalerBackend=dlss").And.NotContain("UpscalerBackend=xess");
    }

    [Fact]
    public void Reapply_RestoresRemovedKeyInsideItsSection()
    {
        Install(Profile(("Render", "UpscalerBackend", "dlss")));
        EditIni("UpscalerBackend=dlss", "");

        _installer.ReapplyIniSettings(_gameDir).Should().BeEmpty();
        _installer.VerifyIniSettings(_gameDir).Should().BeEmpty();
    }

    [Fact]
    public void Reapply_OnCleanIni_DoesNotRewriteTheFile()
    {
        Install(Profile(("Render", "UpscalerBackend", "dlss")));
        var before = ReadIni();
        var stamp = DateTime.UtcNow.AddMinutes(-5);
        File.SetLastWriteTimeUtc(IniPath, stamp);

        _installer.ReapplyIniSettings(_gameDir).Should().BeEmpty();

        ReadIni().Should().Be(before);
        File.GetLastWriteTimeUtc(IniPath).Should().Be(stamp, "nothing needed fixing, so the file must not be touched");
    }

    [Fact]
    public void Reapply_LeavesUnrelatedHandEditsAlone()
    {
        Install(Profile(("Render", "UpscalerBackend", "dlss")));
        EditIni("UpscalerBackend=dlss", "UpscalerBackend=xess");
        EditIni("Width=1920", "Width=2560");

        _installer.ReapplyIniSettings(_gameDir);

        ReadIni().Should().Contain("Width=2560", "Width was never part of what the install applied");
    }

    // ── Info-level log for the FSR runtime version ───────────────────────────────

    [Fact]
    public void Install_TemplateLogAuto_EnablesInfoLevelFileLog()
    {
        Install();

        var ini = ReadIni();
        ini.Should().Contain("LogToFile=true");
        ini.Should().Contain("LogLevel=2");
        ini.Should().NotContain("LogToFile=auto");
    }

    [Fact]
    public void Install_TemplateWithoutLogSection_AddsIt()
    {
        WriteTemplate("[Render]\r\nUpscalerBackend=fsr\r\n");

        Install();

        var ini = ReadIni();
        ini.Should().Contain("[Log]");
        ini.Should().Contain("LogToFile=true");
        ini.Should().Contain("LogLevel=2");
    }

    [Fact]
    public void Install_ProfileDisablesLogToFile_IsRespected()
    {
        Install(Profile(("Log", "LogToFile", "false")));

        var ini = ReadIni();
        ini.Should().Contain("LogToFile=false");
        ini.Should().NotContain("LogToFile=true");
        ini.Should().Contain("LogLevel=auto", "the log level is only set when the install is the one turning the log on");
    }

    [Fact]
    public void Install_ProfileEnablesLogWithTraceLevel_KeepsTheProfileLevel()
    {
        Install(Profile(("Log", "LogToFile", "true"), ("Log", "LogLevel", "0")));

        var ini = ReadIni();
        ini.Should().Contain("LogLevel=0");
        ini.Should().NotContain("LogLevel=2");
    }

    [Fact]
    public void Install_EnabledLog_IsPartOfTheVerifiedSettings()
    {
        Install();
        EditIni("LogToFile=true", "LogToFile=false");

        _installer.VerifyIniSettings(_gameDir).Should().Contain("[Log] LogToFile: expected true, found false");
    }
}
