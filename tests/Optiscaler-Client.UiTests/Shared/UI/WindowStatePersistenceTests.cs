using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using FluentAssertions;
using OptiscalerClient.Services;
using OptiscalerClient.Tests.Common;
using OptiscalerClient.Views;
using Xunit;

namespace OptiscalerClient.Tests.Shared.UI;

[Trait("OS", "Shared")]
public class WindowStatePersistenceTests
{
    private static string ConfigFile => Path.Combine(AppPaths.GetAppDataRoot(), "config.json");

    /// <summary>
    /// Resizing raises dozens of events per second; none of them may write config.json by itself.
    /// The settled size is written once, and closing flushes a change that is still pending.
    /// </summary>
    [AvaloniaFact]
    public async Task Resizing_WritesConfigOnlyOnceTheWindowSettles_AndCloseFlushesPendingChange()
    {
        var window = new MainWindow(new FakeGpuDetectionService());
        window.Show();
        var closed = false;
        try
        {
            // Let the startup saves finish so that only the resizes below are measured.
            await PumpAsync(TimeSpan.FromMilliseconds(1500));
            File.WriteAllText(ConfigFile, "sentinel");

            for (var i = 0; i < 50; i++)
            {
                window.Width = 1100 + i;
                Dispatcher.UIThread.RunJobs();
            }
            File.ReadAllText(ConfigFile).Should().Be("sentinel", "a resize in progress must not touch the disk");

            await PumpAsync(TimeSpan.FromMilliseconds(1500));
            File.ReadAllText(ConfigFile).Should().Contain("1149", "the settled size must be persisted");

            window.Width = 1234;
            window.Close();
            closed = true;
            File.ReadAllText(ConfigFile).Should().Contain("1234", "closing must not lose a pending change");
        }
        finally
        {
            if (!closed) window.Close();
        }
    }

    private static async Task PumpAsync(TimeSpan duration)
    {
        var until = DateTime.UtcNow + duration;
        while (DateTime.UtcNow < until)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }
    }
}
