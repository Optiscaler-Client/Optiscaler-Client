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

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services;

/// <summary>
/// Scans the itch.io app's install locations. Every game the app installs lives in a direct child
/// folder of an install location and carries a <c>.itch</c> metadata folder; the current receipt is
/// <c>.itch/receipt.json.gz</c>, older installs only have <c>.itch/receipt.json</c>. Native Linux
/// titles (no .exe) are skipped because OptiScaler only injects into Windows executables.
///
/// Install locations are discovered from the app's default <c>apps</c> folder (native and Flatpak
/// user-data dirs) plus the legacy <c>preferences.json</c> map. Locations added only in butler's
/// own database cannot be read without a SQLite dependency and are expected to be registered as
/// custom folders instead.
/// </summary>
public class ItchScanner : GameScannerBase
{
    private static readonly string[] UserDataFolderNames = ["itch", "kitch"];

    private readonly IReadOnlyList<string> _installLocations;

    public ItchScanner() : this(GetDefaultInstallLocations())
    {
    }

    // Filesystem paths are case-insensitive on Windows only; on Linux "/Games/A" and "/games/a"
    // are distinct folders and must not collapse into one.
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    /// <summary>Injectable seam for tests and callers that already know the locations.</summary>
    public ItchScanner(IEnumerable<string> installLocations)
    {
        ArgumentNullException.ThrowIfNull(installLocations);
        _installLocations = installLocations
            .Where(location => !string.IsNullOrWhiteSpace(location))
            .Distinct(PathComparer)
            .ToArray();
    }

    protected override List<Game> ScanCore(CancellationToken cancellationToken)
    {
        var games = new List<Game>();
        var seenFolders = new HashSet<string>(PathComparer);

        foreach (var installLocation in _installLocations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(installLocation))
                continue;

            string[] folders;
            try
            {
                folders = Directory.GetDirectories(installLocation);
            }
            catch (Exception ex)
            {
                AppLogger.Shared.Warn(
                    $"[Itch] Error enumerating '{installLocation}': {ex.Message}");
                continue;
            }

            foreach (var folder in folders)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (string.Equals(Path.GetFileName(folder), "downloads", StringComparison.OrdinalIgnoreCase))
                    continue;

                var metadataDir = Path.Combine(folder, ItchReceiptHelper.MetadataFolderName);
                if (!Directory.Exists(metadataDir))
                    continue;

                string fullPath;
                try
                {
                    fullPath = Path.GetFullPath(folder)
                        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                }
                catch
                {
                    continue;
                }

                if (!seenFolders.Add(fullPath))
                    continue;
                if (!ContainsWindowsExecutable(fullPath))
                    continue;

                var receipt = ReadReceipt(metadataDir);
                var folderName = Path.GetFileName(fullPath);
                var name = !string.IsNullOrWhiteSpace(receipt?.Title)
                    ? receipt!.Title!
                    : ItchReceiptHelper.DeriveNameFromFolder(folderName);
                var appId = !string.IsNullOrWhiteSpace(receipt?.GameId)
                    ? "itch:" + receipt!.GameId
                    : "itch:" + folderName;

                games.Add(new Game
                {
                    Name = name,
                    InstallPath = fullPath,
                    AppId = appId,
                    Platform = GamePlatform.Itch
                });
            }
        }

        return games;
    }

    private static ItchReceiptHelper.ReceiptInfo? ReadReceipt(string metadataDir)
    {
        var newReceiptPath = Path.Combine(metadataDir, ItchReceiptHelper.ReceiptFileName);
        if (File.Exists(newReceiptPath))
        {
            try
            {
                using var stream = File.OpenRead(newReceiptPath);
                var info = ItchReceiptHelper.ParseNewReceipt(stream);
                if (info != null) return info;
            }
            catch (Exception ex)
            {
                AppLogger.Shared.Warn(
                    $"[Itch] Error reading receipt '{newReceiptPath}': {ex.Message}");
            }
        }

        var legacyReceiptPath = Path.Combine(metadataDir, ItchReceiptHelper.LegacyReceiptFileName);
        if (File.Exists(legacyReceiptPath))
        {
            try
            {
                var info = ItchReceiptHelper.ParseLegacyReceipt(File.ReadAllText(legacyReceiptPath));
                if (info != null) return info;
            }
            catch (Exception ex)
            {
                AppLogger.Shared.Warn(
                    $"[Itch] Error reading legacy receipt '{legacyReceiptPath}': {ex.Message}");
            }
        }

        return null;
    }

    private static bool ContainsWindowsExecutable(string folder)
    {
        try
        {
            return Directory.EnumerateFiles(folder, "*.exe", new EnumerationOptions
            {
                RecurseSubdirectories = true,
                MaxRecursionDepth = 3,
                IgnoreInaccessible = true,
                MatchCasing = MatchCasing.CaseInsensitive
            }).Any();
        }
        catch (Exception ex)
        {
            AppLogger.Shared.Warn($"[Itch] Could not scan '{folder}' for executables: {ex.Message}");
            return false;
        }
    }

    /// <summary>Default and legacy install locations for the current OS.</summary>
    internal static IReadOnlyList<string> GetDefaultInstallLocations()
    {
        var locations = new List<string>();

        foreach (var userDataDir in GetUserDataDirectories())
        {
            // The app's initial install location ("appdata") is <userData>/apps.
            locations.Add(Path.Combine(userDataDir, "apps"));

            var preferencesPath = Path.Combine(userDataDir, ItchReceiptHelper.PreferencesFileName);
            if (!File.Exists(preferencesPath))
                continue;

            try
            {
                locations.AddRange(ItchReceiptHelper.ParseInstallLocations(File.ReadAllText(preferencesPath)));
            }
            catch (Exception ex)
            {
                AppLogger.Shared.Warn(
                    $"[Itch] Error reading '{preferencesPath}': {ex.Message}");
            }
        }

        return locations
            .Where(location => !string.IsNullOrWhiteSpace(location))
            .Distinct(PathComparer)
            .ToArray();
    }

    internal static IReadOnlyList<string> GetUserDataDirectories()
    {
        var roots = new List<string>();

        if (OperatingSystem.IsWindows())
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (!string.IsNullOrWhiteSpace(appData))
                roots.AddRange(UserDataFolderNames.Select(name => Path.Combine(appData, name)));
        }
        else if (OperatingSystem.IsLinux())
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var configRoot = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (string.IsNullOrWhiteSpace(configRoot) && !string.IsNullOrWhiteSpace(home))
                configRoot = Path.Combine(home, ".config");

            if (!string.IsNullOrWhiteSpace(configRoot))
                roots.AddRange(UserDataFolderNames.Select(name => Path.Combine(configRoot, name)));

            if (!string.IsNullOrWhiteSpace(home))
            {
                var flatpakConfigRoot = Path.Combine(home, ".var", "app", "io.itch.itch", "config");
                roots.AddRange(UserDataFolderNames.Select(name => Path.Combine(flatpakConfigRoot, name)));
            }
        }

        return roots.Distinct(PathComparer).ToArray();
    }
}
