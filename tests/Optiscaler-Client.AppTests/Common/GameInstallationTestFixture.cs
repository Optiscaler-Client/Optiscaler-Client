// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Models;
using OptiscalerClient.Services;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Shared scratch layout for the GameInstallationService family of tests: a temp root, a game
/// directory with a matching <see cref="Game"/> entry, a package cache directory, and cleanup of
/// any external backup-store entries the install wrote.
/// </summary>
internal sealed class GameInstallationTestFixture : IDisposable
{
    private readonly TempDirectoryFixture _temp;
    private readonly BackupStoreService _backupStore = new();
    private readonly List<string> _backupKeys = [];

    public string Root => _temp.Root;
    public string GameDir { get; }
    public string CacheDir { get; }
    public Game Game { get; }

    public GameInstallationTestFixture(
        string label,
        string gameFolder = "Game",
        string gameName = "TestGame",
        string? executablePath = null)
    {
        _temp = new TempDirectoryFixture(label);
        GameDir = Path.Combine(_temp.Root, gameFolder);
        CacheDir = Path.Combine(_temp.Root, "cache");
        Directory.CreateDirectory(GameDir);
        Directory.CreateDirectory(CacheDir);
        Game = TestModelFactories.Game(
            gameName,
            GameDir,
            executablePath: executablePath ?? Path.Combine(GameDir, "game.exe"));
    }

    /// <summary>Registers a game directory whose backup-store entry must be removed on dispose.</summary>
    public void TrackBackup(string gameDir) => _backupKeys.Add(gameDir);

    public void TrackGameBackup() => _backupKeys.Add(GameDir);

    public void Dispose()
    {
        foreach (var key in _backupKeys)
        {
            try
            {
                var dir = _backupStore.GetBackupRoot(key);
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            catch { /* best-effort cleanup */ }
        }

        _temp.Dispose();
    }
}
