using System.Runtime.Versioning;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services;

public class HeroicScanner : GameScannerBase
{
    protected override List<Game> ScanCore(CancellationToken cancellationToken)
    {
        var games = new List<Game>();

        try
        {
            var heroicGames = new List<HeroicLibraryHelper.Entry>();

            var heroicDataPaths = GetHeroicDataPaths();
            foreach (var dataPath in heroicDataPaths)
            {
                if (!Path.Exists(dataPath)) continue;

                var heroicGogDataPath = Path.Combine(dataPath, "gog_store", "installed.json");
                var heroicEpicDataPath = Path.Combine(dataPath, "legendaryConfig", "legendary", "installed.json");

                // A malformed library file must not hide games from the other library.
                if (Path.Exists(heroicGogDataPath))
                {
                    try { heroicGames.AddRange(HeroicLibraryHelper.ParseGog(File.ReadAllText(heroicGogDataPath))); }
                    catch (System.Text.Json.JsonException ex)
                    { System.Diagnostics.Debug.WriteLine($"[Heroic] Error reading GOG library: {ex.Message}"); }
                }

                if (Path.Exists(heroicEpicDataPath))
                {
                    try { heroicGames.AddRange(HeroicLibraryHelper.ParseEpic(File.ReadAllText(heroicEpicDataPath))); }
                    catch (System.Text.Json.JsonException ex)
                    { System.Diagnostics.Debug.WriteLine($"[Heroic] Error reading Epic library: {ex.Message}"); }
                }
            }

            foreach (var game in HeroicLibraryHelper.SelectGames(heroicGames))
            {
                if (Path.Exists(game.InstallPath))
                    games.Add(game);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Heroic] Error scanning: {ex.Message}");
        }

        return games;
    }

    internal static string[] GetHeroicDataPaths()
    {
        if (OperatingSystem.IsWindows())
            return GetHeroicDataPathsWindows();
        return GetHeroicDataPathsLinux();
    }

    [SupportedOSPlatform("windows")]
    private static string[] GetHeroicDataPathsWindows()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var heroicDataPath = Path.Combine(appData, "heroic");
        return [heroicDataPath];
    }

    private static string[] GetHeroicDataPathsLinux()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var dataPaths = new[]
        {
            Path.Combine(home, ".config", "heroic"),
            Path.Combine(home, ".var", "app", "com.heroicgameslauncher.hgl", "config", "heroic"),
        };
        return dataPaths;
    }
}
