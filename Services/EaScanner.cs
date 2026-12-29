using Microsoft.Win32;
using OptiscalerClient.Models;
using System.Runtime.Versioning;

namespace OptiscalerClient.Services;

[SupportedOSPlatform("windows")]
public class EaScanner : GameScannerBase
{
    private readonly string[] REGISTRY_PATHS = new[]
    {
        @"SOFTWARE\WOW6432Node\Electronic Arts\EA Games",
        @"SOFTWARE\Electronic Arts\EA Games"
    };

    protected override List<Game> ScanCore(CancellationToken cancellationToken)
    {
        var games = new List<Game>();

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            foreach (var basePath in REGISTRY_PATHS)
            {
                using var eaGamesKey = baseKey.OpenSubKey(basePath);
                if (eaGamesKey == null) continue;

                foreach (var subKeyName in eaGamesKey.GetSubKeyNames())
                {
                    using var gameKey = eaGamesKey.OpenSubKey(subKeyName);
                    if (gameKey == null) continue;

                    var gameName = gameKey.GetValue("DisplayName") as string ?? subKeyName;
                    var path = gameKey.GetValue("Install Dir") as string;

                    TryAddInstalledGame(games, new Game
                    {
                        AppId = subKeyName,
                        Name = gameName,
                        InstallPath = path ?? string.Empty,
                        Platform = GamePlatform.EA
                    });
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.Shared.Warn($"[EA] Error scanning registry: {ex.Message}");
        }

        return games;
    }
}
