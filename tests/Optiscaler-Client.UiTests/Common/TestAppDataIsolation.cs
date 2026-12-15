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
        SeedReadOnlyState(root);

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

    /// <summary>
    /// Copies the small metadata files from the real AppData root into the throwaway one.
    ///
    /// Several UI tests pick "some other entry" out of a profile or version combo, so they need
    /// those lists to be non-empty — they were quietly getting that from the developer's own
    /// installation. Redirecting to an empty directory makes them fail on a missing alternative
    /// rather than on what they are actually asserting. Copying is a stopgap: the writes now land
    /// in the temp root so nothing of the user's is modified, but the suite still is not
    /// reproducible on a clean machine or in CI until those tests seed their own fixtures.
    ///
    /// Deliberately skips Backups\ and Cache\ — Cache alone runs to several GB, and the version
    /// lists the combos read come from the *_cache.json metadata, not from the packages.
    /// </summary>
    private static void SeedReadOnlyState(string root)
    {
        try
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (string.IsNullOrEmpty(appData)) return;

            var source = Path.Combine(appData, "OptiscalerClient");
            if (!Directory.Exists(source)) return;

            foreach (var file in Directory.GetFiles(source, "*.json"))
                File.Copy(file, Path.Combine(root, Path.GetFileName(file)), overwrite: true);

            var profiles = Path.Combine(source, "Profiles");
            if (!Directory.Exists(profiles)) return;

            // Profiles are split across builtin\ and custom\ subdirectories, so copy the tree.
            var target = Path.Combine(root, "Profiles");
            foreach (var dir in Directory.GetDirectories(profiles, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(target, Path.GetRelativePath(profiles, dir)));
            foreach (var file in Directory.GetFiles(profiles, "*", SearchOption.AllDirectories))
            {
                var dest = Path.Combine(target, Path.GetRelativePath(profiles, file));
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file, dest, overwrite: true);
            }
        }
        catch { /* best-effort: an unseeded root still runs every test that does not need this */ }
    }
}
