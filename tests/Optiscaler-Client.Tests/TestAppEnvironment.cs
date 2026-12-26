// Isolates filesystem-backed services from the developer's real %APPDATA%/~/.config. AppPaths
// caches its root on first use, so the override must be installed before any test touches it;
// a module initializer is the earliest reliable hook in xUnit's pipeline.
using System.Runtime.CompilerServices;

namespace OptiscalerClient.Tests;

internal static class TestAppEnvironment
{
    internal static string Root { get; private set; } = string.Empty;

    [ModuleInitializer]
    internal static void Initialize()
    {
        var assemblyName = typeof(TestAppEnvironment).Assembly.GetName().Name ?? "tests";
        Root = Path.Combine(Path.GetTempPath(), $"optic-{assemblyName}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Root);
        Environment.SetEnvironmentVariable("OPTISCALER_CLIENT_APPDATA", Root);
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try { Directory.Delete(Root, recursive: true); } catch { }
        };
    }

    internal static string NewGameDir(string label)
        => Path.Combine(Path.GetTempPath(), $"optic-game-{label}-{Guid.NewGuid():N}");
}
