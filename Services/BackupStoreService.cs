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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services
{
    /// <summary>
    /// Manages the external backup store for OptiScaler installations.
    /// All backups live under %APPDATA%\OptiscalerClient\Backups\{slug}\
    /// rather than inside the game folder, preventing state corruption.
    /// </summary>
    public class BackupStoreService
    {
        private const string ManifestFileName = "manifest.json";
        private const string FilesDirName = "files";

        private readonly string _backupsRoot;

        // Per-service-instance cache of hashed directory contents (formerly static/process-wide).
        private readonly ConcurrentDictionary<string, (DateTime Stamp, HashSet<string> Hashes)> _cacheHashSetCache =
            new(StringComparer.OrdinalIgnoreCase);

        // Names that are unambiguously OptiScaler's — no game ships these
        private static readonly HashSet<string> _unambiguousResidueNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "OptiScaler.dll", "OptiScaler.ini", "OptiScaler.log",
            "fakenvapi.dll", "fakenvapi.ini", "fakenvapi.log"
        };

        public BackupStoreService()
            : this(new AppDataRoot())
        {
        }

        public BackupStoreService(string appDataRoot)
            : this(new AppDataRoot(appDataRoot))
        {
        }

        public BackupStoreService(IAppDataRoot appDataRoot)
        {
            ArgumentNullException.ThrowIfNull(appDataRoot);
            _backupsRoot = Path.Combine(appDataRoot.RootPath, "Backups");
            Directory.CreateDirectory(_backupsRoot);
        }

        internal int HashCacheEntryCount => _cacheHashSetCache.Count;

        // ── Path helpers ─────────────────────────────────────────────────────────

        public string GetBackupRoot(string gameDir)
            => Path.Combine(_backupsRoot, GameDirectorySlugHelper.ComputeGameSlug(gameDir));

        public string GetFilesDir(string gameDir)
            => Path.Combine(GetBackupRoot(gameDir), FilesDirName);

        public string GetManifestPath(string gameDir)
            => Path.Combine(GetBackupRoot(gameDir), ManifestFileName);

        // ── State queries ─────────────────────────────────────────────────────────

        public bool HasValidBackup(string gameDir)
        {
            var manifestPath = GetManifestPath(gameDir);
            if (!File.Exists(manifestPath))
                return false;

            try
            {
                var json = File.ReadAllText(manifestPath);
                var manifest = JsonSerializer.Deserialize(json, OptimizerContext.Default.InstallationManifest);
                return string.Equals(manifest?.OperationStatus, "committed", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Reverse lookup: the recorded install directory of a committed backup that sits at or under
        /// <paramref name="gameRoot"/>, or null if there is none.
        ///
        /// The store is keyed by a hash of the directory OptiScaler was actually installed into, which
        /// InstallOptiScaler resolves by scanning for the game's real executable — for Cyberpunk 2077
        /// that is "&lt;game&gt;ind", which is neither Game.InstallPath nor one of the hardcoded
        /// UE subfolder candidates, and Game.ExecutablePath can be empty. A caller that only knows the
        /// game root therefore cannot reproduce the key and found no backup at all: detection still saw
        /// the files (it scans recursively), but uninstall targeted the root, removed nothing, and
        /// reported success. Slugs are hashes and cannot be reversed, so match on the manifests instead.
        /// </summary>
        public string? FindBackupDirUnder(string gameRoot)
        {
            if (string.IsNullOrWhiteSpace(gameRoot) || !Directory.Exists(_backupsRoot))
                return null;

            string root;
            try
            {
                root = Path.GetFullPath(gameRoot)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch { return null; }

            foreach (var entry in Directory.GetDirectories(_backupsRoot))
            {
                var manifestPath = Path.Combine(entry, ManifestFileName);
                if (!File.Exists(manifestPath)) continue;

                try
                {
                    var manifest = JsonSerializer.Deserialize(
                        File.ReadAllText(manifestPath), OptimizerContext.Default.InstallationManifest);
                    if (!string.Equals(manifest?.OperationStatus, "committed", StringComparison.OrdinalIgnoreCase))
                        continue;
                    // A standalone component's record (its own store key, same InstalledGameDirectory)
                    // isn't OptiScaler's and would otherwise win "first match" over the real one.
                    if (!string.IsNullOrEmpty(manifest!.ComponentId))
                        continue;

                    var installed = manifest!.InstalledGameDirectory;
                    if (string.IsNullOrWhiteSpace(installed) || !Directory.Exists(installed)) continue;

                    var full = Path.GetFullPath(installed)
                        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    // Case-insensitive matching here would select the wrong backup on Linux
                    // (where directories are case-sensitive) and restore one game's files into
                    // another. SafePath applies the platform's own comparison rules.
                    if (SafePath.IsUnderRoot(root, full))
                    {
                        // ponytail: first match wins — one game root is never expected to hold two
                        // committed backups. Pick the deepest match if that ever stops holding.
                        ServiceLog.Log($"[BackupStore] Reverse lookup matched '{full}' under '{root}'");
                        return full;
                    }
                }
                catch (Exception ex)
                {
                    ServiceLog.Log($"[BackupStore] Reverse lookup skipped '{entry}': {ex.Message}");
                }
            }

            return null;
        }

        public InstallationManifest? LoadManifest(string gameDir)
        {
            var manifestPath = GetManifestPath(gameDir);
            if (!File.Exists(manifestPath))
                return null;

            try
            {
                var json = File.ReadAllText(manifestPath);
                return JsonSerializer.Deserialize(json, OptimizerContext.Default.InstallationManifest);
            }
            catch (Exception ex)
            {
                ServiceLog.Log($"[BackupStore] Failed to load manifest for '{gameDir}': {ex.Message}");
                return null;
            }
        }

        public void SaveManifest(string gameDir, InstallationManifest manifest)
        {
            var backupRoot = GetBackupRoot(gameDir);
            Directory.CreateDirectory(backupRoot);

            var manifestPath = GetManifestPath(gameDir);
            var tmpPath = manifestPath + ".tmp";

            var json = JsonSerializer.Serialize(manifest, OptimizerContext.Default.InstallationManifest);
            File.WriteAllText(tmpPath, json);
            File.Move(tmpPath, manifestPath, overwrite: true);
        }

        // ── Backup / Restore ──────────────────────────────────────────────────────

        /// <summary>
        /// Copies {gameDir}/{relativePath} into the external backup store keyed by storeKey.
        /// storeKey is the game root (game.InstallPath) used for slug computation.
        /// gameDir is the actual directory where the file lives on disk.
        /// Returns true if the file was backed up, false if it didn't exist.
        /// </summary>
        public bool BackupFile(string storeKey, string gameDir, string relativePath)
        {
            // A link planted below either root would redirect the copy outside of it.
            if (!SafePath.TryResolveUnderRootWithoutLinks(gameDir, relativePath, out var src) ||
                !SafePath.TryResolveUnderRootWithoutLinks(GetFilesDir(storeKey), relativePath, out var dst))
            {
                ServiceLog.Log($"[BackupStore] Refusing unsafe backup path '{relativePath}' for '{gameDir}'.");
                return false;
            }

            if (!File.Exists(src))
                return false;

            var dstDir = Path.GetDirectoryName(dst);
            if (!string.IsNullOrEmpty(dstDir))
                Directory.CreateDirectory(dstDir!);

            File.Copy(src!, dst!, overwrite: true);
            return true;
        }

        /// <summary>
        /// Restores a backed-up file back into the game directory.
        /// storeKey is the game root (game.InstallPath) used for slug computation.
        /// gameDir is the actual directory where the file should be restored to.
        /// Returns true if the restore succeeded.
        /// </summary>
        public bool RestoreFile(string storeKey, string gameDir, string relativePath, string? backupRelativePath = null)
        {
            var effectiveRelative = string.IsNullOrWhiteSpace(backupRelativePath) ? relativePath : backupRelativePath;
            // Restoring through a link in the game folder would overwrite a file somewhere else
            // (potentially outside the game entirely); refuse instead of following it.
            if (!SafePath.TryResolveUnderRootWithoutLinks(GetFilesDir(storeKey), effectiveRelative, out var src) ||
                !SafePath.TryResolveUnderRootWithoutLinks(gameDir, relativePath, out var dst))
            {
                ServiceLog.Log($"[BackupStore] Refusing unsafe restore path '{relativePath}' / '{effectiveRelative}' for '{gameDir}'.");
                return false;
            }

            if (!File.Exists(src))
                return false;

            var dstDir = Path.GetDirectoryName(dst);
            if (!string.IsNullOrEmpty(dstDir) && !Directory.Exists(dstDir))
                Directory.CreateDirectory(dstDir!);

            File.Copy(src!, dst!, overwrite: true);
            return true;
        }

        /// <summary>
        /// Deletes the entire backup store entry for the given game directory.
        /// </summary>
        public void DeleteBackup(string gameDir)
        {
            var backupRoot = GetBackupRoot(gameDir);
            if (Directory.Exists(backupRoot))
            {
                try { Directory.Delete(backupRoot, true); }
                catch (Exception ex) { ServiceLog.Log($"[BackupStore] Could not delete backup root '{backupRoot}': {ex.Message}"); }
            }
        }

        // ── Residue detection ─────────────────────────────────────────────────────

        /// <summary>
        /// Returns the list of relative paths in gameDir that are unambiguously OptiScaler
        /// residues from a previous install: files with known OptiScaler-only names, or whose
        /// SHA-256 matches a file in any of the provided cache directories.
        /// </summary>
        public IReadOnlyList<string> FindResiduesInGameDir(
            string gameDir,
            IEnumerable<string> knownArtifactNames,
            IEnumerable<string> cacheDirs)
        {
            var residues = new List<string>();
            var cacheHashes = BuildCacheHashSet(cacheDirs);

            foreach (var artifactName in knownArtifactNames)
            {
                // Handle sub-paths like plugins\OptiPatcher.asi, but never let a profile-provided
                // artifact name point outside the game directory.
                if (!SafePath.TryResolveUnderRoot(gameDir, artifactName, out var fullPath) || !File.Exists(fullPath))
                    continue;

                if (_unambiguousResidueNames.Contains(Path.GetFileName(artifactName)))
                {
                    residues.Add(artifactName);
                    continue;
                }

                // Hash-match against any cached version
                var hash = TryComputeSha256(fullPath);
                if (hash != null && cacheHashes.Contains(hash))
                {
                    residues.Add(artifactName);
                }
            }

            return residues;
        }

        // ── Legacy migration ──────────────────────────────────────────────────────

        /// <summary>
        /// Migrates a legacy in-folder backup ({gameDir}/OptiScalerBackup/) to the external
        /// backup store. Does NOT delete the legacy folder — that happens on the next uninstall.
        /// Idempotent: if an external backup already exists for this gameDir, returns true immediately.
        /// </summary>
        public bool MigrateFromLegacy(string legacyManifestPath)
        {
            if (!File.Exists(legacyManifestPath))
                return false;

            InstallationManifest? manifest;
            try
            {
                var json = File.ReadAllText(legacyManifestPath);
                manifest = JsonSerializer.Deserialize(json, OptimizerContext.Default.InstallationManifest);
            }
            catch (Exception ex)
            {
                ServiceLog.Log($"[BackupStore][Migration] Could not parse manifest '{legacyManifestPath}': {ex.Message}");
                return false;
            }

            if (manifest == null)
                return false;

            // Determine gameDir from the manifest (authoritative path)
            var legacyBackupDir = Path.GetDirectoryName(legacyManifestPath)!;
            var gameDir = manifest.InstalledGameDirectory
                ?? Path.GetDirectoryName(legacyBackupDir);

            if (string.IsNullOrEmpty(gameDir))
                return false;

            // Already migrated?
            if (HasValidBackup(gameDir))
            {
                ServiceLog.Log($"[BackupStore][Migration] External backup already exists for '{gameDir}', skipping.");
                return true;
            }

            // Collect all backup file relative paths (union of both v1 and v2 tracking)
            var filesToCopy = new HashSet<string>(
                OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            foreach (var f in manifest.BackedUpFiles)
                filesToCopy.Add(f);
            foreach (var f in manifest.FilesOverwritten)
                filesToCopy.Add(f.BackupRelativePath ?? f.RelativePath);

            var filesDir = GetFilesDir(gameDir);
            Directory.CreateDirectory(filesDir);

            var copiedCount = 0;
            foreach (var relativePath in filesToCopy)
            {
                if (!SafePath.TryResolveUnderRootWithoutLinks(legacyBackupDir, relativePath, out var src) ||
                    !SafePath.TryResolveUnderRootWithoutLinks(filesDir, relativePath, out var dst))
                {
                    ServiceLog.Log($"[BackupStore][Migration] Skipping unsafe path '{relativePath}' from '{legacyManifestPath}'.");
                    continue;
                }

                if (!File.Exists(src))
                    continue;

                var dstDir = Path.GetDirectoryName(dst);
                if (!string.IsNullOrEmpty(dstDir))
                    Directory.CreateDirectory(dstDir);

                File.Copy(src!, dst!, overwrite: true);

                // Verify copy
                if (new FileInfo(dst!).Length != new FileInfo(src!).Length)
                    throw new IOException($"[BackupStore][Migration] Size mismatch after copying '{relativePath}'");

                copiedCount++;
            }

            // Stamp manifest with migration metadata and save to external store
            manifest.MigrationSource = "legacy_v1";
            SaveManifest(gameDir, manifest);

            ServiceLog.Log($"[BackupStore][Migration] Migrated '{gameDir}': {copiedCount} backup file(s) moved to external store. Legacy folder preserved until next uninstall.");
            return true;
        }

        // ── Private helpers ───────────────────────────────────────────────────────

        private static DateTime GetDirectoryStamp(string path)
        {
            try
            {
                // Use the newest last-write time among the directory and its files so any change
                // (added/removed/modified cached artifact) invalidates the cached hash set.
                var stamp = Directory.GetLastWriteTimeUtc(path);
                foreach (var file in Directory.EnumerateFiles(path, "*.*", SearchOption.AllDirectories))
                {
                    var ft = File.GetLastWriteTimeUtc(file);
                    if (ft > stamp) stamp = ft;
                }
                return stamp;
            }
            catch
            {
                return DateTime.MinValue;
            }
        }

        private HashSet<string> BuildCacheHashSet(IEnumerable<string> cacheDirs)
        {
            var hashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var cacheDir in cacheDirs)
            {
                if (!Directory.Exists(cacheDir))
                    continue;

                try
                {
                    var stamp = GetDirectoryStamp(cacheDir);
                    if (!_cacheHashSetCache.TryGetValue(cacheDir, out var cached) || cached.Stamp != stamp)
                    {
                        var dirHashes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var file in Directory.EnumerateFiles(cacheDir, "*.*", SearchOption.AllDirectories))
                        {
                            var hash = TryComputeSha256(file);
                            if (hash != null)
                                dirHashes.Add(hash);
                        }
                        cached = (stamp, dirHashes);
                        _cacheHashSetCache[cacheDir] = cached;
                    }

                    foreach (var h in cached.Hashes)
                        hashes.Add(h);
                }
                catch (Exception ex)
                {
                    ServiceLog.Log($"[BackupStore] Could not hash files in cache dir '{cacheDir}': {ex.Message}");
                }
            }
            return hashes;
        }

        private static string? TryComputeSha256(string filePath)
        {
            try
            {
                using var sha = SHA256.Create();
                using var stream = File.OpenRead(filePath);
                return Convert.ToHexString(sha.ComputeHash(stream));
            }
            catch
            {
                return null;
            }
        }
    }
}
