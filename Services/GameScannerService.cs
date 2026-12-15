// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using System.Collections.Concurrent;
using System.IO;
using System.Text.Json;

namespace OptiscalerClient.Services;

public class GameScannerService
{
    private readonly IDiagnosticSink _diagnostics = AppServices.Diagnostics;

    private readonly IReadOnlyList<ScannerRegistration> _registrations;
    private readonly IReadOnlyList<IGameScanner> _scanners;
    private readonly ExclusionService _exclusions;

    public GameScannerService()
        : this(PlatformServiceFactory.CreateScannerProvider())
    {
    }

    public GameScannerService(IScannerProvider provider)
        : this(provider.GetScanners())
    {
    }

    /// <summary>Runs the supplied scanners in order with no source filters.</summary>
    public GameScannerService(IReadOnlyList<IGameScanner> scanners)
        : this(ScannerRegistry.AllEnabled(scanners))
    {
    }

    public GameScannerService(
        IReadOnlyList<ScannerRegistration> registrations,
        IDiagnosticSink? diagnostics = null,
        ExclusionService? exclusions = null)
    {
        ArgumentNullException.ThrowIfNull(registrations);
        _diagnostics = diagnostics ?? AppServices.Diagnostics;
        _registrations = registrations;
        _scanners = registrations.Select(registration => registration.Scanner).ToArray();

        // The install-dir config.json is only the shipped template. The effective exclusion
        // list lives in the AppData config the user actually edits (see ComponentManagementService).
        // Fall back to the template on a fresh install, and also when an older AppData config
        // has no ScanExclusions key: ComponentManagementService merges the template rules into
        // its in-memory config, but ExclusionService would otherwise use only five hard-coded
        // defaults here. An explicitly empty array is a real user choice and is left alone.
        var appDataConfig = Path.Combine(AppPaths.GetAppDataRoot(), "config.json");
        var templateConfig = Path.Combine(AppContext.BaseDirectory, "config.json");
        var configPath = File.Exists(appDataConfig) && HasScanExclusions(appDataConfig)
            ? appDataConfig
            : templateConfig;
        _exclusions = exclusions ?? AppServices.CreateExclusions(configPath);
    }

    private static bool HasScanExclusions(string configPath)
    {
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(configPath));
            return doc.RootElement.TryGetProperty("ScanExclusions", out var arr) &&
                   arr.ValueKind == JsonValueKind.Array;
        }
        catch
        {
            return false;
        }
    }

    public async Task<List<Game>> ScanAllGamesAsync(ScanSourcesConfig? scanConfig = null, IReadOnlyCollection<string>? allowedDriveRoots = null, CancellationToken cancellationToken = default)
    {
        return await Task.Run(async () =>
        {
            _diagnostics.Log("[Scanner] Executing global game scan across all platforms...");
            GameAnalyzerService.LoadCacheFromDisk();

            if (scanConfig == null)
                scanConfig = new ScanSourcesConfig();

            bool IsDriveAllowed(Game game)
            {
                if (allowedDriveRoots == null || allowedDriveRoots.Count == 0)
                    return true;
                try
                {
                    var root = Path.GetPathRoot(game.InstallPath);
                    if (string.IsNullOrEmpty(root)) return false;
                    return allowedDriveRoots.Contains(root, StringComparer.OrdinalIgnoreCase);
                }
                catch { return false; }
            }

            // ── 1. Parallel platform scanner discovery ───────────────────────────
            // The registry defines the order; run every enabled scanner in parallel, exactly
            // as before, but pass the caller's token through to each scanner.
            var platformTasks = new List<Task<List<Game>>>();

            for (var i = 0; i < _registrations.Count; i++)
            {
                var registration = _registrations[i];
                if (!registration.Descriptor.IsEnabled(scanConfig))
                    continue;

                platformTasks.Add(ScanPlatformAsync(_scanners[i], registration.Descriptor, cancellationToken));
            }

            var platformResults = await Task.WhenAll(platformTasks).ConfigureAwait(false);

            // ── 2. Merge, filter, and add custom folder games ───────────────────
            var allScannedGames = platformResults
                .SelectMany(batch => batch)
                .Where(g => !_exclusions.IsExcluded(g) && IsDriveAllowed(g))
                .ToList();

            if (scanConfig.CustomFolders != null && scanConfig.CustomFolders.Count > 0)
            {
                _diagnostics.Log($"[Scanner] Scanning {scanConfig.CustomFolders.Count} custom folder(s)...");
                foreach (var customFolder in scanConfig.CustomFolders)
                {
                    try
                    {
                        var customGames = ScanCustomFolder(customFolder);
                        _diagnostics.Log($"[Scanner] Found {customGames.Count} games in '{customFolder}'");
                        allScannedGames.AddRange(customGames.Where(g => !_exclusions.IsExcluded(g) && IsDriveAllowed(g)));
                    }
                    catch (Exception ex)
                    {
                        _diagnostics.Log($"[Scanner] Error scanning custom folder '{customFolder}': {ex.Message}");
                    }
                }
            }

            // Launchers can report the same install dir (Heroic vs. native Epic/GOG, Lutris
            // shortcuts into Steam, overlapping custom folders). Collapse them before analysis
            // so a single installation is not shown twice with different AppIds.
            allScannedGames = ScanGameListHelper.Deduplicate(allScannedGames);

            // ── 3. Parallel game analysis (up to 4 concurrent) ─────────────────
            var analyzer = AppServices.Analyzer;
            var games = new Game[allScannedGames.Count];
            Parallel.For(0, allScannedGames.Count, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
            {
                var game = allScannedGames[i];
                analyzer.AnalyzeGame(game);
                games[i] = game;
            });

            GameAnalyzerService.FlushCacheToDisk();

            var result = ScanGameListHelper.Order(games);
            _diagnostics.Log($"[Scanner] Scan completed. Found {result.Count} games (UpscalerFilter={scanConfig.UpscalerFilter}).");
            return result;
        }, cancellationToken);
    }

    private static async Task<List<Game>> ScanPlatformAsync(
        IGameScanner scanner, ScannerDescriptor descriptor, CancellationToken cancellationToken)
    {
        try
        {
            AppServices.Diagnostics.Log($"[Scanner] Scanning {descriptor.LibraryLabel}...");
            return await scanner.ScanAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // One broken platform must not discard the others' results.
            AppServices.Diagnostics.Log($"[Scanner] {descriptor.ErrorLabel} scan error: {ex.Message}");
            return new List<Game>();
        }
    }

    private List<Game> ScanCustomFolder(string rootFolder)
    {
        var games = new List<Game>();

        if (!Directory.Exists(rootFolder))
        {
            _diagnostics.Log($"[Scanner] Custom folder does not exist: {rootFolder}");
            return games;
        }

        try
        {
            // Get all subdirectories (game folders)
            var gameFolders = Directory.GetDirectories(rootFolder);

            foreach (var gameFolder in gameFolders)
            {
                try
                {
                    // Find all .exe files in this game folder (recursive, but limited depth)
                    var exeFiles = Directory.GetFiles(gameFolder, "*.exe", new EnumerationOptions
                    {
                        RecurseSubdirectories = true,
                        MaxRecursionDepth = 3,
                        IgnoreInaccessible = true
                    });

                    foreach (var exePath in exeFiles)
                    {
                        // Use the cleaned game folder name as the display name
                        var rawFolderName = Path.GetFileName(gameFolder);
                        var gameName = CleanFolderName(rawFolderName);

                        // Skip common non-game executables
                        var exeName = Path.GetFileNameWithoutExtension(exePath).ToLower();
                        if (exeName.Contains("unins") || exeName.Contains("setup") ||
                            exeName.Contains("installer") || exeName.Contains("crash") ||
                            exeName.Contains("launcher") && !exeName.Contains("game"))
                        {
                            continue;
                        }

                        var game = new Game
                        {
                            Name = gameName,
                            ExecutablePath = exePath,
                            InstallPath = gameFolder,
                            Platform = GamePlatform.Custom,
                            // AppId uses raw folder name to uniquely identify the game (no double prefix)
                            AppId = rawFolderName
                        };

                        games.Add(game);
                        _diagnostics.Log($"[Scanner] Found custom game: {gameName} ({Path.GetFileName(exePath)})");

                        // Only take the first valid exe per game folder to avoid duplicates
                        break;
                    }
                }
                catch (Exception ex)
                {
                    _diagnostics.Log($"[Scanner] Error scanning game folder '{gameFolder}': {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            _diagnostics.Log($"[Scanner] Error accessing custom folder '{rootFolder}': {ex.Message}");
        }

        return games;
    }

    private static readonly System.Text.RegularExpressions.Regex SceneSuffixRegex =
        new(@"\s*-[A-Za-z0-9_.]+$", System.Text.RegularExpressions.RegexOptions.Compiled);
    private static readonly System.Text.RegularExpressions.Regex YearSuffixRegex =
        new(@"\s*[\(\-]\s*\d{4}\s*[\)]?\s*$", System.Text.RegularExpressions.RegexOptions.Compiled);
    private static readonly string[] EditionNames = { "Deluxe", "Ultimate", "Gold", "GOTY", "Complete", "Enhanced", "Remastered", "Definitive" };
    private static readonly System.Text.RegularExpressions.Regex[] EditionRegexes =
        EditionNames.Select(p => new System.Text.RegularExpressions.Regex(
            $@"\s*-?\s*{p}\s*(Edition)?\s*$",
            System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.IgnoreCase)).ToArray();
    private static readonly System.Text.RegularExpressions.Regex PrefixRegex =
        new(@"^(Custom|Rune|Razor|PLAZA|CODEX|RELOADED|FLT|SKIDROW|CPY|PROPHET|HOODLUM|SiMPLEX)\s+",
            System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>
    /// Converts a raw scene/release folder name into a human-readable game display name.
    /// e.g. "Custom_Alan.Wake.2.Deluxe.Edition-InsaneRamZes" → "Alan Wake 2"
    /// </summary>
    public static string CleanFolderName(string folderName)
    {
        var cleaned = folderName;

        // Replace underscores and dots with spaces if used as word separators. Both are checked
        // against the original name: "Custom_Alan.Wake.2" mixes them, and replacing "_" first
        // used to add a space that then skipped the dots.
        if (!cleaned.Contains(' '))
            cleaned = cleaned.Replace('_', ' ').Replace('.', ' ');

        // Remove scene/release group suffixes like "-InsaneRamZes", "-CODEX", "-FLT", etc.
        cleaned = SceneSuffixRegex.Replace(cleaned, "");

        // Remove year suffixes like "(2024)", "- 2024"
        cleaned = YearSuffixRegex.Replace(cleaned, "");

        // Remove edition suffixes
        foreach (var editionRegex in EditionRegexes)
        {
            cleaned = editionRegex.Replace(cleaned, "");
        }

        // Remove scene/release group prefixes that appear before the real game name
        cleaned = PrefixRegex.Replace(cleaned, "");

        return cleaned.Trim();
    }
}
