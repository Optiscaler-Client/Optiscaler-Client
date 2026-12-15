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

using System.Collections.Generic;
using System.IO;
using System.Linq;
using OptiscalerClient.Services;

namespace OptiscalerClient.Helpers
{
    public static partial class Fsr4Int8DllHelper
    {
        /// <summary>Returns the full path to whichever known DLL name exists in the directory, or null.</summary>
        public static string? FindIn(string directory)
        {
            foreach (var name in KnownFileNames)
            {
                var path = Path.Combine(directory, name);
                if (File.Exists(path)) return path;
            }
            return null;
        }

        /// <summary>
        /// Attempts to find a file in the game directory that corresponds to the given standard FSR DLL name,
        /// even if it was renamed by the developers (e.g., Hogwarts Legacy renames the loader).
        /// It checks the OriginalFilename and FileDescription metadata via
        /// GameAnalyzerService.GetOriginalFilenameAndDescription — not FileVersionInfo directly, which
        /// silently returns nothing for both fields on Linux (it can't parse PE version resources
        /// there), so this whole renamed-file lookup used to just never match on Linux at all.
        /// </summary>
        public static string? FindRenamedTarget(string gameDir, string standardName)
        {
            var standardPath = Path.Combine(gameDir, standardName);
            if (File.Exists(standardPath)) return standardPath;

            var logicalKey = GetLogicalKey(standardName);
            var searchWord = logicalKey switch
            {
                "FrameGeneration" => "Frame Generation",
                "RadianceCache" => "Radiance Cache",
                _ => logicalKey
            };

            try
            {
                var possibleFiles = System.IO.Directory.GetFiles(gameDir, "*fidelityfx*.dll")
                                    .Concat(System.IO.Directory.GetFiles(gameDir, "*amdxc*.dll"))
                                    .Distinct(System.StringComparer.OrdinalIgnoreCase);

                foreach (var file in possibleFiles)
                {
                    var (originalFilename, fileDescription) = GameAnalyzerService.GetOriginalFilenameAndDescription(file);

                    if (string.Equals(originalFilename, standardName, System.StringComparison.OrdinalIgnoreCase))
                        return file;

                    if (!string.IsNullOrEmpty(searchWord) &&
                        (fileDescription?.Contains(searchWord, System.StringComparison.OrdinalIgnoreCase) == true))
                    {
                        return file;
                    }
                }
            }
            catch
            {
                // Ignore any IO or access exceptions
            }

            return null;
        }

        public static bool ExistsIn(string directory) => FindIn(directory) != null;

        /// <summary>Returns the full path to whichever swap-target name exists directly in the game's root, or null.</summary>
        public static string? FindSwapTargetIn(string gameDir, bool includeRdna2Companion = true)
        {
            var names = includeRdna2Companion ? SwapTargetFileNames : KnownFileNames;
            foreach (var name in names)
            {
                var path = Path.Combine(gameDir, name);
                if (File.Exists(path)) return path;
            }
            return null;
        }

        /// <summary>
        /// Determines, for a package's recognized files, exactly which (targetPath, sourceContentPath)
        /// pairs a swap should write. The two "Upscaler" names (legacy/current) are alternate names for
        /// the same conceptual file and collapse into a single candidate: if either already exists in
        /// gameDir, that exact name is kept as the target (so a game hardcoded to load one specific
        /// filename keeps working) — otherwise the package's own filename is used. Every other known
        /// file (Loader/FrameGeneration/Denoiser/RadianceCache) has one canonical name, so it maps
        /// 1:1 to gameDir + that name. Shared by ManageGameWindow's interactive swap and
        /// BulkInstallWindow's batch swap (which applies every candidate without prompting).
        /// </summary>
        public static List<(string TargetPath, string SourceContentPath)> BuildSwapCandidates(
            string gameDir, string cacheDir, IEnumerable<string> packagedFiles)
        {
            var files = packagedFiles as IList<string> ?? packagedFiles.ToList();
            var candidates = new List<(string, string)>();

            // FSR 3.1 games (e.g. Ratchet & Clank) only load the monolithic amd_fidelityfx_dx12.dll, so a
            // file copied in under any other name is ignored. When the package ships a loader, the loader
            // takes that name and finds the providers (upscaler, frame generation...) next to it by their
            // canonical names, keeping frame generation working. Without a loader, the upscaler itself
            // replaces it (it exports the same ffx* API, but has no frame generation).
            var monolithicPath = Path.Combine(gameDir, MonolithicFileName);
            var existingMonolithic = File.Exists(monolithicPath) ? monolithicPath : null;
            bool packagedLoader = files.Contains(LoaderFileName, System.StringComparer.OrdinalIgnoreCase);

            var upscalerNames = new[] { LegacyFileName, CurrentFileName };
            var packagedUpscaler = files.FirstOrDefault(f => upscalerNames.Contains(f, System.StringComparer.OrdinalIgnoreCase));
            if (packagedUpscaler != null)
            {
                var existingUpscaler = FindRenamedTarget(gameDir, LegacyFileName) ?? FindRenamedTarget(gameDir, CurrentFileName)
                                       ?? (packagedLoader ? null : existingMonolithic);
                var targetName = existingUpscaler != null ? Path.GetFileName(existingUpscaler) : packagedUpscaler;
                candidates.Add((Path.Combine(gameDir, targetName), Path.Combine(cacheDir, packagedUpscaler)));
            }

            foreach (var extra in new[] { RadianceCacheFileName, LoaderFileName, FrameGenerationFileName, DenoiserFileName })
            {
                if (files.Contains(extra, System.StringComparer.OrdinalIgnoreCase))
                {
                    var existingExtra = FindRenamedTarget(gameDir, extra);
                    if (existingExtra == null && extra == LoaderFileName) existingExtra = existingMonolithic;
                    var targetName = existingExtra != null ? Path.GetFileName(existingExtra) : extra;
                    var targetPath = Path.Combine(gameDir, targetName);
                    // Never write two package files onto the same target (the last one would win).
                    if (candidates.Any(c => string.Equals(c.Item1, targetPath, System.StringComparison.OrdinalIgnoreCase)))
                        continue;
                    candidates.Add((targetPath, Path.Combine(cacheDir, extra)));
                }
            }

            return candidates;
        }
    }
}
