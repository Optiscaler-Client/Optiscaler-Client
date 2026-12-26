using OptiscalerClient.Models;
using System.Runtime.Versioning;

namespace OptiscalerClient.Services;

[SupportedOSPlatform("windows")]

public class UbisoftScanner : GameScannerBase
{
    protected override List<Game> ScanCore(CancellationToken cancellationToken)
    {
        var games = new List<Game>();

        try
        {
            foreach (var entry in WindowsUninstallRegistryHelper.GetEntries())
            {
                // Uplay games usually start with "Uplay Install "
                if (!entry.SubKeyName.StartsWith("Uplay Install ", StringComparison.OrdinalIgnoreCase))
                    continue;

                var gameName = entry.DisplayName;
                var path = entry.InstallLocation;

                TryAddInstalledGame(games, new Game
                {
                    AppId = entry.SubKeyName.Replace("Uplay Install ", "").Trim(),
                    Name = gameName ?? string.Empty,
                    InstallPath = path ?? string.Empty,
                    Platform = GamePlatform.Ubisoft
                });
            }
        }
        catch (Exception ex)
        {
            AppLogger.Shared.Warn($"[Ubisoft] Error scanning registry: {ex.Message}");
        }

        return games;
    }
}
