// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services;

public class GamePersistenceService
{
    private readonly string _filePath;
    // Shared across instances: multiple services can write the same games.json.
    private static readonly object _lock = new();

    public GamePersistenceService()
    {
        var folder = AppPaths.GetAppDataRoot();
        _filePath = Path.Combine(folder, "games.json");
    }

    public void SaveGames(IEnumerable<Game> games)
    {
        lock (_lock)
        {
            var json = JsonSerializer.Serialize(games.ToList(), OptimizerContext.Default.ListGame);
            var dir = Path.GetDirectoryName(_filePath) ?? ".";
            Directory.CreateDirectory(dir);
            var tmpPath = Path.Combine(dir, $".{Path.GetFileName(_filePath)}.{Guid.NewGuid():N}.tmp");
            try
            {
                File.WriteAllText(tmpPath, json);
                File.Move(tmpPath, _filePath, overwrite: true);
            }
            finally
            {
                try { if (File.Exists(tmpPath)) File.Delete(tmpPath); } catch { /* best effort */ }
                // Drop a leftover legacy temp file from an older interrupted write as well.
                try
                {
                    var legacyTmp = _filePath + ".tmp";
                    if (File.Exists(legacyTmp)) File.Delete(legacyTmp);
                }
                catch { /* best effort */ }
            }
        }
    }

    public List<Game> LoadGames()
    {
        lock (_lock)
        {
            if (!File.Exists(_filePath))
            {
                return new List<Game>();
            }

            try
            {
                var json = File.ReadAllText(_filePath);
                var games = JsonSerializer.Deserialize(json, OptimizerContext.Default.ListGame) ?? new List<Game>();
                MigrateMisclassifiedManualGames(games);
                return games;
            }
            catch (Exception ex)
            {
                ServiceLog.Log($"[GamePersistence] Failed to load games: {ex.Message}");
                return new List<Game>();
            }
        }
    }

    // 1.0.6 inserted GamePlatform.Lutris before Manual in the enum, shifting its integer
    // value. Since Platform is persisted as a raw int, every game added manually under
    // 1.0.5 deserializes as Lutris instead of Manual after upgrading. Manually-added
    // games always get an AppId of "Manual_<guid>" (see BtnAddManual_Click), while real
    // Lutris scans always use the Lutris slug as AppId, so that prefix reliably tells
    // the two apart without risking a genuine Lutris game.
    private void MigrateMisclassifiedManualGames(List<Game> games)
    {
        bool migrated = false;

        foreach (var game in games)
        {
            if (game.Platform == GamePlatform.Lutris && game.AppId.StartsWith("Manual_", StringComparison.Ordinal))
            {
                game.Platform = GamePlatform.Manual;
                migrated = true;
            }
        }

        if (migrated)
        {
            ServiceLog.Log("[GamePersistence] Migrated misclassified Manual games back from Lutris.");
            SaveGames(games);
        }
    }
}
