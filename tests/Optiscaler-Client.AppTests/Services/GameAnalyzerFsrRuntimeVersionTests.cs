using FluentAssertions;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Coverage for <see cref="GameAnalyzerService.ReadFsrRuntimeVersion"/>: the FSR version OptiScaler
/// reports in OptiScaler.log ("FfxApi Dx12 SR version: x.y.z"), shown in Manage as "AMD FSR in use".
/// </summary>
[Trait("OS", "Shared")]
public sealed class GameAnalyzerFsrRuntimeVersionTests : IDisposable
{
    private readonly string _gameDir;

    public GameAnalyzerFsrRuntimeVersionTests()
    {
        _gameDir = Path.Combine(Path.GetTempPath(), $"FsrRuntimeTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_gameDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_gameDir))
            Directory.Delete(_gameDir, recursive: true);
    }

    private string WriteLog(params string[] lines) => WriteLogIn(_gameDir, lines);

    private static string WriteLogIn(string dir, params string[] lines)
    {
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "OptiScaler.log");
        File.WriteAllLines(path, lines);
        return path;
    }

    private string WriteIni()
    {
        var path = Path.Combine(_gameDir, "OptiScaler.ini");
        File.WriteAllText(path, "[Log]\nLogToFile=true\n");
        return path;
    }

    [Fact]
    public void NoLog_ReturnsNull()
    {
        GameAnalyzerService.ReadFsrRuntimeVersion(_gameDir).Should().BeNull();
    }

    [Fact]
    public void LogWithSrVersionLine_ReturnsTheVersion()
    {
        WriteLog("[12:00:00.000] [info] OptiScaler v0.9.4",
                 "[12:00:01.000] [info] FfxApi Dx12 SR version: 4.0.2");

        GameAnalyzerService.ReadFsrRuntimeVersion(_gameDir).Should().Be("4.0.2");
    }

    [Fact]
    public void AsyncLogFormat_WithTabs_ReturnsTheVersion()
    {
        // LOG_ASYNC builds use "%H:%M:%S.%f\t%L\t%v" instead of the bracketed pattern.
        WriteLog("12:00:01.000000\tI\tFfxApi Dx12 SR version: 4.1.1");

        GameAnalyzerService.ReadFsrRuntimeVersion(_gameDir).Should().Be("4.1.1");
    }

    [Fact]
    public void FirstSrLineWins_LaterDenoiserAndRadianceLinesAreIgnored()
    {
        // OptiScaler logs the denoiser and radiance cache with the same "SR version" text, after
        // the upscaler - only the first one is the upscaler.
        WriteLog("FfxApi Dx12 version: 2.3.0",
                 "FfxApi Dx12 SR version: 4.1.1",
                 "FfxApi Dx12 FG version: 4.0.1",
                 "FfxApi Dx12 SR version: 1.0.0",
                 "FfxApi Dx12 SR version: 1.2.0");

        GameAnalyzerService.ReadFsrRuntimeVersion(_gameDir).Should().Be("4.1.1");
    }

    [Fact]
    public void MainAndFgLinesOnly_ReturnsNull()
    {
        WriteLog("FfxApi Dx12 version: 2.3.0", "FfxApi Dx12 FG version: 4.0.1");

        GameAnalyzerService.ReadFsrRuntimeVersion(_gameDir).Should().BeNull("neither line is the upscaler");
    }

    [Fact]
    public void VulkanOrDx11Game_WithoutFfxDx12Lines_ReturnsNull()
    {
        WriteLog("[info] OptiScaler v0.9.4", "[info] FfxApi Vulkan version: 1.1.4");

        GameAnalyzerService.ReadFsrRuntimeVersion(_gameDir).Should().BeNull();
    }

    [Fact]
    public void MarkerMatch_IsCaseInsensitive()
    {
        WriteLog("ffxapi dx12 sr VERSION: 4.0.3");

        GameAnalyzerService.ReadFsrRuntimeVersion(_gameDir).Should().Be("4.0.3");
    }

    [Fact]
    public void LogInOptiScalerSubfolder_IsFound()
    {
        WriteLogIn(Path.Combine(_gameDir, "OptiScaler"), "FfxApi Dx12 SR version: 4.0.2");

        GameAnalyzerService.ReadFsrRuntimeVersion(_gameDir).Should().Be("4.0.2");
    }

    [Fact]
    public void LogOlderThanIni_IsTreatedAsStale()
    {
        var log = WriteLog("FfxApi Dx12 SR version: 4.0.2");
        var ini = WriteIni();
        File.SetLastWriteTimeUtc(log, DateTime.UtcNow.AddHours(-2));
        File.SetLastWriteTimeUtc(ini, DateTime.UtcNow.AddHours(-1));

        GameAnalyzerService.ReadFsrRuntimeVersion(_gameDir).Should().BeNull(
            "a log written before the current config belongs to a previous install");
    }

    [Fact]
    public void LogNewerThanIni_IsUsed()
    {
        var log = WriteLog("FfxApi Dx12 SR version: 4.0.2");
        var ini = WriteIni();
        File.SetLastWriteTimeUtc(ini, DateTime.UtcNow.AddHours(-2));
        File.SetLastWriteTimeUtc(log, DateTime.UtcNow.AddHours(-1));

        GameAnalyzerService.ReadFsrRuntimeVersion(_gameDir).Should().Be("4.0.2");
    }

    [Fact]
    public void LogStillOpenByTheGame_CanBeRead()
    {
        var log = WriteLog("FfxApi Dx12 SR version: 4.0.2");

        // The game keeps OptiScaler.log open for writing while it runs.
        using var writer = new FileStream(log, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        GameAnalyzerService.ReadFsrRuntimeVersion(_gameDir).Should().Be("4.0.2");
    }

    [Fact]
    public void MissingGameDir_ReturnsNullInsteadOfThrowing()
    {
        GameAnalyzerService.ReadFsrRuntimeVersion(Path.Combine(_gameDir, "missing")).Should().BeNull();
    }
}
