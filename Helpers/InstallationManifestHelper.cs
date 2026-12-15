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
using OptiscalerClient.Models;

namespace OptiscalerClient.Helpers
{
    /// <summary>
    /// Pure (filesystem-free) decisions used to record what an install changed so uninstall can
    /// restore original files and delete only files OptiScaler created. Kept separate from
    /// GameInstallationService so the data-loss-sensitive rules can be tested in isolation.
    /// </summary>
    public static class InstallationManifestHelper
    {
        /// <summary>AMD's redistributable FidelityFX SDK DLLs (amd_fidelityfx_*). Games with native FSR
        /// ship the exact same official builds OptiScaler bundles (e.g. Crimson Desert), so neither the
        /// name nor the hash tells a leftover from a game file: never delete one blindly.</summary>
        public static bool IsGameOwnableFfxDll(string relativePath) =>
            Path.GetFileName(relativePath).StartsWith("amd_fidelityfx_", StringComparison.OrdinalIgnoreCase);

        /// <summary>True only when the manifest's pre-install snapshot proves the file did not exist
        /// before the install, i.e. it can only be ours.</summary>
        public static bool WasAbsentBeforeInstall(InstallationManifest manifest, string relativePath) =>
            manifest.PreInstallKeyFiles.Any(k => !k.Existed &&
                k.RelativePath.Equals(relativePath, StringComparison.OrdinalIgnoreCase));

        /// <summary>Finds a cached file by name, ignoring case. Null when no match exists.</summary>
        public static string? FindCacheFile(IEnumerable<string> cacheFiles, string fileName) =>
            cacheFiles.FirstOrDefault(f =>
                Path.GetFileName(f).Equals(fileName, StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Decides whether a shared <c>plugins</c> folder may be deleted: only when everything left in
        /// it is ours (the .asi plugins this client installs). Anything else - a foreign mod, a
        /// subdirectory, or a symlink - keeps the folder. Kept here because getting it wrong costs
        /// users other mods (e.g. Cyberpunk's Cyber Engine Tweaks).
        /// </summary>
        public static bool ShouldRemovePluginsDirectory(
            IEnumerable<string> remainingEntries,
            IEnumerable<string>? knownPluginFileNames = null)
        {
            var ours = new HashSet<string>(knownPluginFileNames ?? [], StringComparer.OrdinalIgnoreCase);

            foreach (var entry in remainingEntries)
            {
                var name = Path.GetFileName(entry.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                if (string.IsNullOrEmpty(name) || !ours.Contains(name))
                    return false;
            }

            // An empty folder is safe to remove as well.
            return true;
        }

        /// <summary>Builds a case-insensitive lookup of the pre-install key-file snapshots. Blank
        /// relative paths are ignored; a later snapshot for the same path replaces an earlier one.</summary>
        public static Dictionary<string, KeyFileSnapshot> BuildPreInstallStateMap(InstallationManifest? manifest)
        {
            var map = new Dictionary<string, KeyFileSnapshot>(StringComparer.OrdinalIgnoreCase);
            if (manifest?.PreInstallKeyFiles == null)
                return map;

            foreach (var snapshot in manifest.PreInstallKeyFiles)
            {
                if (string.IsNullOrWhiteSpace(snapshot.RelativePath))
                    continue;

                map[snapshot.RelativePath] = snapshot;
            }

            return map;
        }

        /// <summary>
        /// Filters manifest-supplied relative paths before any destructive use (delete, overwrite,
        /// restore). The backup store and legacy in-folder manifest are user-editable files, so a
        /// tampered <c>RelativePath</c> must never be allowed to point outside the game directory.
        /// </summary>
        public static IReadOnlyList<string> GetSafeRelativePaths(IEnumerable<string> relativePaths)
        {
            var safe = new List<string>();
            foreach (var relativePath in relativePaths)
                if (IsSafeRelativePath(relativePath))
                    safe.Add(relativePath);
            return safe;
        }

        public static bool IsSafeRelativePath(string relativePath) =>
            SafePath.IsSafeRelativePath(relativePath);

        /// <summary>Records a file mutation in the manifest: an existing game file goes to
        /// FilesOverwritten (restored on uninstall), a newly created file to FilesCreated (deleted
        /// on uninstall). A repeated mutation of the same path updates the existing record.</summary>
        public static void TrackManifestFileMutation(
            InstallationManifest manifest,
            string relativePath,
            bool existedBefore,
            string? preInstallHash,
            string? postInstallHash)
        {
            if (string.IsNullOrWhiteSpace(relativePath))
                return;

            if (existedBefore)
            {
                var record = manifest.FilesOverwritten.FirstOrDefault(
                    x => x.RelativePath.Equals(relativePath, StringComparison.OrdinalIgnoreCase));

                if (record == null)
                {
                    record = new ManifestFileRecord
                    {
                        RelativePath = relativePath,
                        BackupRelativePath = relativePath
                    };
                    manifest.FilesOverwritten.Add(record);
                }

                record.ExistedBefore = true;
                record.PreInstallSha256 = preInstallHash;
                record.PostInstallSha256 = postInstallHash;
            }
            else
            {
                var record = manifest.FilesCreated.FirstOrDefault(
                    x => x.RelativePath.Equals(relativePath, StringComparison.OrdinalIgnoreCase));

                if (record == null)
                {
                    record = new ManifestFileRecord
                    {
                        RelativePath = relativePath,
                        BackupRelativePath = null
                    };
                    manifest.FilesCreated.Add(record);
                }

                record.ExistedBefore = false;
                record.PreInstallSha256 = null;
                record.PostInstallSha256 = postInstallHash;
            }
        }
    }
}
