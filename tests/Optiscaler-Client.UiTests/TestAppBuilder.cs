using Avalonia;
using Avalonia.Headless;

// This assembly attribute is required by Avalonia.Headless.XUnit.
// It must be declared exactly once per test assembly and points to
// the AppBuilder factory that configures Avalonia for headless runs.
[assembly: AvaloniaTestApplication(typeof(OptiscalerClient.Tests.TestAppBuilder))]

namespace OptiscalerClient.Tests;

public class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
                     .UseHeadless(new AvaloniaHeadlessPlatformOptions
                     {
                         UseHeadlessDrawing = true
                     });
}
