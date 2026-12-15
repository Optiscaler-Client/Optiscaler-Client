using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using System.IO;
using System.Text.Json;

namespace OptiscalerClient.Services;

public class EpicScanner : GameScannerBase
{
    private const string MANIFESTS_REL_PATH = @"Epic\EpicGamesLauncher\Data\Manifests";
    // New Epic Games Launcher (Early Preview, "eglv2") keeps its installs here instead of the .item manifests.
    private const string EGLV2_DIR_NAME = "com.epicgames.eglv2";

    private readonly string? _overrideProgramData;
    private readonly string? _overrideEglv2Dir;

    public EpicScanner() { }

    internal EpicScanner(string programData, string eglv2Dir)
    {
        _overrideProgramData = programData;
        _overrideEglv2Dir = eglv2Dir;
    }

    protected override List<Game> ScanCore(CancellationToken cancellationToken)
    {
        var games = ScanLegacyManifests();

        // A game can be known to both launchers; the legacy manifest wins (it carries the DLC filter).
        var knownPaths = new HashSet<string>(games.Select(g => NormalizePath(g.InstallPath)), StringComparer.OrdinalIgnoreCase);
        foreach (var game in ScanEglv2())
        {
            if (knownPaths.Add(NormalizePath(game.InstallPath)))
                games.Add(game);
        }

        return games;
    }

    private List<Game> ScanLegacyManifests()
    {
        var games = new List<Game>();
        var programData = _overrideProgramData ?? Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var manifestsPath = Path.Combine(programData, MANIFESTS_REL_PATH);

        if (!Directory.Exists(manifestsPath))
            return games;

        var itemFiles = Directory.GetFiles(manifestsPath, "*.item");

        foreach (var file in itemFiles)
        {
            try
            {
                var json = File.ReadAllText(file);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                // Check categories
                bool isGame = false;
                if (root.TryGetProperty("AppCategories", out var categoriesElement))
                {
                    foreach (var category in categoriesElement.EnumerateArray())
                    {
                        if (category.GetString() == "games")
                        {
                            isGame = true;
                            break;
                        }
                    }
                }

                if (!isGame) continue;

                // Check if main game app (not DLC)
                var appName = root.GetProperty("AppName").GetString();
                var mainGameAppName = root.GetProperty("MainGameAppName").GetString();

                if (appName != mainGameAppName) continue;

                var displayName = root.GetProperty("DisplayName").GetString();
                var installLocation = root.GetProperty("InstallLocation").GetString();
                var catalogItemId = root.GetProperty("CatalogItemId").GetString();

                if (string.IsNullOrEmpty(displayName) || string.IsNullOrEmpty(installLocation)) continue;

                if (Directory.Exists(installLocation))
                {
                    games.Add(new Game
                    {
                        Name = displayName,
                        InstallPath = installLocation,
                        Platform = GamePlatform.Epic,
                        AppId = catalogItemId ?? "Unknown"
                    });
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Epic] Error parsing manifest '{file}': {ex.Message}");
            }
        }

        return games;
    }

    /// <summary>
    /// Reads the new launcher's installations.jsonl: an append-only log (header line, then one line per
    /// state change of an install). The last line of each installationId is its current state. The game's
    /// title is not in that file; it comes from the launcher's library/catalog caches, keyed by itemId.
    /// Preview format, so every field is optional and anything unreadable is skipped.
    /// </summary>
    private List<Game> ScanEglv2()
    {
        var games = new List<Game>();
        var dataDir = _overrideEglv2Dir ?? GetEglv2DataDir();
        var installationsFile = Path.Combine(dataDir, "installations.jsonl");
        if (!File.Exists(installationsFile))
            return games;

        string jsonl;
        try
        {
            // The launcher appends to this file while running, hence the share flags.
            using var stream = new FileStream(installationsFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            jsonl = reader.ReadToEnd();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Epic] Error reading '{installationsFile}': {ex.Message}");
            return games;
        }

        var latest = Eglv2ManifestHelper.ParseInstallations(jsonl);
        Dictionary<string, string>? titles = null;
        foreach (var installation in latest.Values)
        {
            if (!installation.Complete || !Directory.Exists(installation.Directory)) continue;

            titles ??= LoadEglv2Titles(dataDir);
            games.Add(new Game
            {
                Name = Eglv2ManifestHelper.PickTitle(titles, installation.ItemId, installation.Directory),
                InstallPath = installation.Directory,
                Platform = GamePlatform.Epic,
                AppId = Eglv2ManifestHelper.PickAppId(installation)
            });
        }

        return games;
    }

    /// <summary>itemId → title from the per-account library cache, then the catalog cache.</summary>
    private static Dictionary<string, string> LoadEglv2Titles(string dataDir)
    {
        var titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var cacheDir = Path.Combine(dataDir, "cache", "prod");

        try
        {
            var accountDir = Path.Combine(cacheDir, "account");
            if (Directory.Exists(accountDir))
            {
                foreach (var file in Directory.EnumerateFiles(accountDir, "library-cache.json", SearchOption.AllDirectories))
                {
                    foreach (var (itemId, title) in Eglv2ManifestHelper.ParseLibraryCache(File.ReadAllText(file)))
                        titles.TryAdd(itemId, title);
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Epic] Error reading library cache: {ex.Message}");
        }

        try
        {
            var catalogFile = Path.Combine(cacheDir, "catalog-cache.json");
            if (File.Exists(catalogFile))
            {
                foreach (var (itemId, title) in Eglv2ManifestHelper.ParseCatalogCache(File.ReadAllText(catalogFile)))
                    titles.TryAdd(itemId, title);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Epic] Error reading catalog cache: {ex.Message}");
        }

        return titles;
    }

    internal static string GetEglv2DataDir() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), EGLV2_DIR_NAME);

    private static string NormalizePath(string path) => path.TrimEnd('\\', '/');
}
