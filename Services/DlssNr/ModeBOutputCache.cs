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
using System.IO;
using System.Linq;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services.DlssNr;

/// <summary>
/// Machine-wide cache of the converted DLSS-NR weights and the proxy DLL that came with them.
/// Seeded from the first successful install of either mode, consumed only by Mode B.
/// </summary>
public sealed class ModeBOutputCache : IModeBOutputCache
{
    public const string VersionFileName = "_source_version.txt";

    private readonly string _cacheDir;
    private readonly string _weightsFileName;
    private readonly string _stagedExeFileName;
    private readonly string _nvngxFileName;
    private readonly BackupStoreService _backupStore;
    private readonly IDiagnosticSink _log;

    public ModeBOutputCache(
        string cacheDir,
        string weightsFileName,
        string stagedExeFileName,
        string nvngxFileName,
        BackupStoreService backupStore,
        IDiagnosticSink log)
    {
        _cacheDir = cacheDir;
        _weightsFileName = weightsFileName;
        _stagedExeFileName = stagedExeFileName;
        _nvngxFileName = nvngxFileName;
        _backupStore = backupStore;
        _log = log ?? NullDiagnosticSink.Instance;
    }

    public string CacheDirPath => _cacheDir;

    public string WeightsPath => Path.Combine(_cacheDir, _weightsFileName);

    public bool IsCached() => File.Exists(WeightsPath);

    public long GetSize()
    {
        if (!Directory.Exists(_cacheDir)) return 0;
        return Directory.GetFiles(_cacheDir).Sum(f => new FileInfo(f).Length);
    }

    public void Delete()
    {
        if (Directory.Exists(_cacheDir)) Directory.Delete(_cacheDir, recursive: true);
    }

    /// <summary>Caches every file a just-finished install produced (either mode), except the
    /// setup.exe and nvngx_dlssnr.dll copies (already cached independently). Called once, right
    /// after a real (non-cached) install succeeds.</summary>
    public void CacheFrom(IModInstallSession session, string version)
    {
        var manifest = _backupStore.LoadManifest(session.ManifestStoreKey);
        if (manifest == null) return;

        Directory.CreateDirectory(_cacheDir);
        var copied = 0;
        foreach (var f in manifest.FilesCreated)
        {
            if (string.Equals(f.RelativePath, _stagedExeFileName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(f.RelativePath, _nvngxFileName, StringComparison.OrdinalIgnoreCase))
                continue;

            var source = Path.Combine(session.GameDir, f.RelativePath);
            if (!File.Exists(source)) continue;
            File.Copy(source, Path.Combine(_cacheDir, f.RelativePath), overwrite: true);
            copied++;
        }

        if (copied == 0) return; // nothing game-invariant was produced — don't claim a cache exists
        File.WriteAllText(Path.Combine(_cacheDir, VersionFileName), version);
        _log.Log($"[DlssNrOnAmd] Cached Mode B output ({copied} file(s)) — future \"Mod + OptiScaler\" installs will skip danielblnc's installer.");
    }

    /// <summary>Skips staging/running danielblnc's installer entirely by copying the cached Mode B
    /// output into this game's folder. Backs up any pre-existing top-level DLL a cached file would
    /// collide with, same as a real install session would. Returns false when nothing is cached.</summary>
    public bool TryApply(Game game, string gameDir, string danielVersion, string manifestStoreKey)
    {
        if (!IsCached()) return false;

        var manifest = new InstallationManifest
        {
            OperationStatus = "committed",
            StartedAtUtc = DateTime.UtcNow.ToString("O"),
            FinishedAtUtc = DateTime.UtcNow.ToString("O"),
            IncludesOptiscaler = false,
            InstalledGameDirectory = gameDir,
        };

        foreach (var cachedFile in Directory.GetFiles(_cacheDir))
        {
            var name = Path.GetFileName(cachedFile);
            if (string.Equals(name, VersionFileName, StringComparison.OrdinalIgnoreCase)) continue;

            var destPath = Path.Combine(gameDir, name);
            var existedBefore = File.Exists(destPath);
            if (existedBefore && name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                _backupStore.BackupFile(manifestStoreKey, gameDir, name);

            File.Copy(cachedFile, destPath, overwrite: true);

            if (existedBefore)
                manifest.FilesOverwritten.Add(new ManifestFileRecord { RelativePath = name, BackupRelativePath = name, ExistedBefore = true });
            else
                manifest.FilesCreated.Add(new ManifestFileRecord { RelativePath = name, ExistedBefore = false });
        }

        _backupStore.SaveManifest(manifestStoreKey, manifest);

        var versionFile = Path.Combine(_cacheDir, VersionFileName);
        var sourceVersion = File.Exists(versionFile) ? File.ReadAllText(versionFile).Trim() : danielVersion;

        game.PendingDlssNrOnAmdMode = null;
        game.PendingDlssNrOnAmdVersion = null;
        game.IsDlssNrOnAmdInstalled = true;
        game.DlssNrOnAmdVersion = string.IsNullOrWhiteSpace(sourceVersion) ? danielVersion : sourceVersion;
        game.InstalledDlssNrOnAmdMode = "daniel-and-opti";

        _log.Log($"[DlssNrOnAmd] Reused cached Mode B output for '{gameDir}' — skipped danielblnc's installer.");
        return true;
    }
}
