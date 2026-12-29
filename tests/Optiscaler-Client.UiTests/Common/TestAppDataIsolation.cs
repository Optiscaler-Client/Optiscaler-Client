using System.Runtime.CompilerServices;

namespace OptiscalerClient.Tests.Common;

/// <summary>
/// Points the application's AppData root at a throwaway directory for the whole test run.
///
/// Without this, every test that touches ComponentManagementService or BackupStoreService reads
/// and writes the real <c>%APPDATA%\OptiscalerClient</c>: the run overwrites the developer's own
/// config.json, leaves backup entries behind, and — worse for the suite itself — lets tests see
/// each other's residue and whatever state the real installation happens to be in. That is why
/// several UI tests failed in a full run and passed when executed alone.
///
/// A module initializer is used because <c>AppPaths.GetAppDataRoot</c> caches its answer on first
/// call: this has to win the race against any test or fixture that touches a service, and module
/// initializers run before any other code in the assembly.
/// </summary>
internal static class TestAppDataIsolation
{
    [ModuleInitializer]
    internal static void Redirect()
    {
        // Honour an externally supplied root (CI may want it somewhere specific), otherwise make
        // one per run so concurrent runs cannot collide.
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPTISCALER_CLIENT_APPDATA")))
            return;

        var root = Path.Combine(Path.GetTempPath(), $"OptiscalerClientTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        Environment.SetEnvironmentVariable("OPTISCALER_CLIENT_APPDATA", root);

        // Leaving one temp directory per run behind would accumulate, so clear it on exit.
        // Best-effort: a crashed run just leaves it for the OS temp cleaner.
        AppDomain.CurrentDomain.ProcessExit += (_, _) =>
        {
            try
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
            catch { /* best-effort */ }
        };
    }

}
