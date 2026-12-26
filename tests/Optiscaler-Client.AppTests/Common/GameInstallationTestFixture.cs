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
        Game = new Game
        {
            Name = gameName,
            InstallPath = GameDir,
            ExecutablePath = executablePath ?? Path.Combine(GameDir, "game.exe")
        };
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
