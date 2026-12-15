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

namespace OptiscalerClient.Services.Installation;

/// <summary>Resolves where OptiScaler is (or will be) installed and handles platform-specific
/// layout quirks. Keeps the public static helpers on GameInstallationService thin wrappers.</summary>
public interface IGameLayoutResolver
{
    string? DetermineInstallDirectory(Game game);
    string? DetermineMainExecutable(Game game);
    string ResolveExtrasRootInstance(string gameDir);
    string ResolveOptiScalerIniPathInstance(string gameDir);
    string? GetShadowedRootCopy(string gameDir, string destPath);
    IEnumerable<string> ResolveKnownDirectoriesIgnoreCaseInstance(string parentDir, string name);
    void EnsureAgilitySdkCasingAlias(string gameDir, InstallationManifest manifest, ITransactionJournal journal);
}

public class GameLayoutResolver : IGameLayoutResolver
{
    private readonly IDiagnosticSink _diagnostics = AppServices.Diagnostics;

    public GameLayoutResolver(IDiagnosticSink? diagnostics = null)
    {
        _diagnostics = diagnostics ?? AppServices.Diagnostics;
    }

    public string? DetermineInstallDirectory(Game game)
    {
        if (string.IsNullOrEmpty(game.InstallPath) || !Directory.Exists(game.InstallPath))
        {
            // If InstallPath is missing, try ExecutablePath
            if (!string.IsNullOrEmpty(game.ExecutablePath) && File.Exists(game.ExecutablePath))
                return Path.GetDirectoryName(game.ExecutablePath);

            return null;
        }

        var mainExe = DetermineMainExecutable(game);
        var bestMatchDir = mainExe != null ? Path.GetDirectoryName(mainExe) : null;
        if (bestMatchDir != null && Directory.Exists(bestMatchDir))
        {
            return bestMatchDir;
        }

        // Fallback to the main install path, if nothing else works
        return game.InstallPath;
    }

    /// <summary>The game's main executable — the one DetermineInstallDirectory's folder comes from —
    /// found by scanning the install folder (Unreal's Binaries\Win64 first, launcher/crash
    /// reporter/setup stubs excluded, then name, size and nearby upscaler DLLs).</summary>
    public string? DetermineMainExecutable(Game game)
    {
        if (string.IsNullOrEmpty(game.InstallPath) || !Directory.Exists(game.InstallPath))
        {
            return !string.IsNullOrEmpty(game.ExecutablePath) && File.Exists(game.ExecutablePath)
                ? game.ExecutablePath
                : null;
        }

        // Rule 1: Try to extract in the same folder as the main .exe, scan to find it.
        string[] allExes = Array.Empty<string>();
        try
        {
            allExes = Directory.GetFiles(game.InstallPath, "*.exe", SearchOption.AllDirectories);
        }
        catch (Exception ex)
        {
            _diagnostics.Log($"[Install] Could not enumerate executables in '{game.InstallPath}': {ex.Message}");
        }

        // Rule 2: Unreal Engine always ships its real executables under "<Project>\Binaries\Win64".
        // Where such a folder exists, restrict the candidate pool to those executables — a
        // structural convention, unlike the name/size/DLL heuristic, which files coming and
        // going (e.g. a native upscaler DLL removed by Folder Cleanup) can flip.
        var binariesWin64Exes = allExes.Where(IsUnderBinariesWin64).ToArray();
        var candidateExes = binariesWin64Exes.Length > 0 ? binariesWin64Exes : allExes;

        string? bestMatch = null;

        if (candidateExes.Length > 0)
        {
            int bestScore = -1;
            string? bestExe = null;
            var gameNameLetters = new string(game.Name.Where(char.IsLetterOrDigit).ToArray());

            foreach (var exePath in candidateExes)
            {
                var fileName = Path.GetFileNameWithoutExtension(exePath);

                if (fileName.Contains("Crash", StringComparison.OrdinalIgnoreCase) ||
                    fileName.Contains("Redist", StringComparison.OrdinalIgnoreCase) ||
                    fileName.Contains("Setup", StringComparison.OrdinalIgnoreCase) ||
                    fileName.Contains("Launcher", StringComparison.OrdinalIgnoreCase) ||
                    fileName.Contains("UnrealCEFSubProcess", StringComparison.OrdinalIgnoreCase) ||
                    fileName.Contains("Prerequisites", StringComparison.OrdinalIgnoreCase))
                    continue;

                int score = 0;
                var exeLetters = new string(fileName.Where(char.IsLetterOrDigit).ToArray());

                if (!string.IsNullOrEmpty(exeLetters) && !string.IsNullOrEmpty(gameNameLetters))
                {
                    if (exeLetters.Contains(gameNameLetters, StringComparison.OrdinalIgnoreCase) ||
                        gameNameLetters.Contains(exeLetters, StringComparison.OrdinalIgnoreCase))
                    {
                        score += 15;
                    }
                }

                if (IsUnderBinariesWin64(exePath)) score += 5;

                try
                {
                    if (new FileInfo(exePath).Length > 5 * 1024 * 1024) score += 10;
                }
                catch (Exception ex)
                {
                    _diagnostics.Log($"[Install] Could not read file info for '{exePath}': {ex.Message}");
                }

                var exeDir = Path.GetDirectoryName(exePath);
                if (exeDir != null)
                {
                    try
                    {
                        var dlls = Directory.GetFiles(exeDir, "*.dll", SearchOption.TopDirectoryOnly);
                        foreach (var dll in dlls)
                        {
                            var dllName = Path.GetFileName(dll).ToLowerInvariant();
                            if (dllName.Contains("amd") || dllName.Contains("fsr") || dllName.Contains("nvngx") ||
                                dllName.Contains("dlss") || dllName.Contains("sl.interposer") || dllName.Contains("xess"))
                            {
                                score += 25; // High confidence if scaling DLLs are nearby
                                break;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        _diagnostics.Log($"[Install] Could not enumerate DLLs in '{exeDir}': {ex.Message}");
                    }
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestExe = exePath;
                }
            }

            bestMatch = bestExe;

            if (bestMatch == null)
            {
                if (!string.IsNullOrEmpty(game.ExecutablePath) && File.Exists(game.ExecutablePath))
                {
                    bestMatch = game.ExecutablePath;
                }
                else if (binariesWin64Exes.Length == 1)
                {
                    bestMatch = binariesWin64Exes[0];
                }
            }
        }
        else if (allExes.Length == 0 && !string.IsNullOrEmpty(game.ExecutablePath) && File.Exists(game.ExecutablePath))
        {
            bestMatch = game.ExecutablePath;
        }

        return bestMatch;
    }

    /// <summary>Checks whether an executable sits directly under a "Binaries/Win64" folder,
    /// independent of the OS path separator.</summary>
    public static bool IsUnderBinariesWin64(string exePath)
    {
        var win64Dir = Path.GetDirectoryName(exePath);
        if (string.IsNullOrEmpty(win64Dir) || !string.Equals(Path.GetFileName(win64Dir), "Win64", StringComparison.OrdinalIgnoreCase))
            return false;

        var binariesDir = Path.GetDirectoryName(win64Dir);
        return !string.IsNullOrEmpty(binariesDir) && string.Equals(Path.GetFileName(binariesDir), "Binaries", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Fallback for older uninstalls: UE5's Phoenix or generic Binaries/Win64 layout.</summary>
    public static string DetectCorrectInstallDirectory(string baseDir)
    {
        var phoenixPath = Path.Combine(baseDir, "Phoenix", "Binaries", "Win64");
        if (Directory.Exists(phoenixPath)) return phoenixPath;

        var binariesPath = Path.Combine(baseDir, "Binaries", "Win64");
        if (Directory.Exists(binariesPath)) return binariesPath;

        return baseDir;
    }

    /// <summary>Where add-on installs should write. Asks disk which layout the installed package
    /// used; no version/channel check so custom imports work too.</summary>
    public static string ResolveExtrasRoot(string gameDir) =>
        Directory.Exists(Path.Combine(gameDir, "OptiScaler"))
            ? Path.Combine(gameDir, "OptiScaler")
            : gameDir;

    public string ResolveExtrasRootInstance(string gameDir) => ResolveExtrasRoot(gameDir);

    /// <summary>Always prefers gameDir root (where a package's own ini lands); falls back to
    /// gameDir\OptiScaler\ only if it's not at root. Returns the root path for creation.</summary>
    public static string ResolveOptiScalerIniPath(string gameDir)
    {
        var rootPath = Path.Combine(gameDir, "OptiScaler.ini");
        if (File.Exists(rootPath)) return rootPath;
        var nestedPath = Path.Combine(gameDir, "OptiScaler", "OptiScaler.ini");
        return File.Exists(nestedPath) ? nestedPath : rootPath;
    }

    public string ResolveOptiScalerIniPathInstance(string gameDir) => ResolveOptiScalerIniPath(gameDir);

    /// <summary>Enumerates file system ENTRIES, not directories, on purpose: once uninstall removes
    /// the real folder, a casing alias becomes a dangling symlink that Directory.Exists no longer sees.</summary>
    public static IEnumerable<string> ResolveKnownDirectoriesIgnoreCase(string parentDir, string name)
    {
        if (!Directory.Exists(parentDir)) yield break;

        string[] matches;
        try
        {
            matches = Directory.EnumerateFileSystemEntries(parentDir)
                .Where(d => string.Equals(Path.GetFileName(d), name, StringComparison.OrdinalIgnoreCase))
                .Where(d => Directory.Exists(d) || InstallationFileOps.IsLink(d))
                .ToArray();
        }
        catch (Exception ex)
        {
            AppServices.Diagnostics.Log($"[Install] Could not scan '{parentDir}' for '{name}': {ex.Message}");
            yield break;
        }

        foreach (var match in matches) yield return match;
    }

    public IEnumerable<string> ResolveKnownDirectoriesIgnoreCaseInstance(string parentDir, string name) =>
        ResolveKnownDirectoriesIgnoreCase(parentDir, name);

    /// <summary>When <paramref name="destPath"/> sits in gameDir\OptiScaler\ and the game has its own
    /// copy of the same FidelityFX DLL in gameDir, returns that root copy — it must receive the same
    /// content, or the game keeps loading its own version. Null otherwise.</summary>
    public string? GetShadowedRootCopy(string gameDir, string destPath)
    {
        var fileName = Path.GetFileName(destPath);
        if (!InstallationArtifactCatalog.ShadowableFfxFileNames.Contains(fileName, StringComparer.OrdinalIgnoreCase))
            return null;

        var destDir = Path.GetFullPath(Path.GetDirectoryName(destPath) ?? "");
        if (string.Equals(destDir, Path.GetFullPath(gameDir), StringComparison.OrdinalIgnoreCase))
            return null;

        var rootCopy = Path.Combine(gameDir, fileName);
        return File.Exists(rootCopy) ? rootCopy : null;
    }

    /// <summary>True when a game-ownable FidelityFX DLL on disk is provably the copy we wrote:
    /// absent before the install AND still byte-identical to the manifest's post-install hash.</summary>
    public static bool IsProvablyOurFfxCopy(InstallationManifest? manifest, string gameDir, string relativePath)
    {
        if (manifest == null || !InstallationManifestHelper.WasAbsentBeforeInstall(manifest, relativePath))
            return false;

        var createdHash = manifest.FilesCreated
            .FirstOrDefault(f => f.RelativePath.Equals(relativePath, StringComparison.OrdinalIgnoreCase))
            ?.PostInstallSha256;
        return !string.IsNullOrEmpty(createdHash) &&
               string.Equals(InstallationFileOps.ComputeSha256(Path.Combine(gameDir, relativePath)), createdHash, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Linux-only: guarantees a "D3D12_OptiScaler" directory (capital S) exists next to
    /// whichever OptiScaler layout was just installed, aliasing the one the package actually
    /// shipped when its casing differs. OptiScaler hardcodes that lookup; on a case-sensitive
    /// filesystem the stable 0.9.x spelling ("D3D12_Optiscaler") otherwise falls back to FSR 3.</summary>
    public void EnsureAgilitySdkCasingAlias(string gameDir, InstallationManifest manifest, ITransactionJournal journal)
    {
        if (!OperatingSystem.IsLinux()) return;

        var parents = new HashSet<string>(StringComparer.Ordinal) { gameDir, ResolveExtrasRoot(gameDir) };

        foreach (var parentDir in parents)
        {
            var existing = ResolveKnownDirectoriesIgnoreCase(parentDir, InstallationArtifactCatalog.AgilitySdkDirectoryName).ToList();
            if (existing.Count == 0) continue;
            if (existing.Any(d => string.Equals(Path.GetFileName(d), InstallationArtifactCatalog.AgilitySdkDirectoryName, StringComparison.Ordinal)))
                continue;

            // Alias the real folder, never another link — the resolver also reports links so
            // that uninstall can see dangling ones.
            var source = existing.FirstOrDefault(d => !InstallationFileOps.IsLink(d));
            if (source == null) continue;

            var aliasPath = Path.Combine(parentDir, InstallationArtifactCatalog.AgilitySdkDirectoryName);
            var relativeAlias = Path.GetRelativePath(gameDir, aliasPath);

            try
            {
                journal.CaptureDirectoryChain(aliasPath);
                Directory.CreateSymbolicLink(aliasPath, Path.GetFileName(source));
                _diagnostics.Log($"[Install][Linux] Linked Agility SDK '{relativeAlias}' -> '{Path.GetFileName(source)}'");
            }
            catch (Exception ex)
            {
                _diagnostics.Log($"[Install][Linux] Could not symlink Agility SDK folder ({ex.Message}), copying instead");
                try
                {
                    Directory.CreateDirectory(aliasPath);
                    foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
                    {
                        var destFile = Path.Combine(aliasPath, Path.GetRelativePath(source, file));
                        Directory.CreateDirectory(Path.GetDirectoryName(destFile)!);
                        journal.CaptureFile(Path.GetRelativePath(gameDir, destFile));
                        File.Copy(file, destFile, overwrite: true);
                        manifest.InstalledFiles.Add(Path.GetRelativePath(gameDir, destFile));
                    }
                    _diagnostics.Log($"[Install][Linux] Copied Agility SDK folder to '{relativeAlias}'");
                }
                catch (Exception copyEx)
                {
                    _diagnostics.Log($"[Install][Linux] Failed to provide '{relativeAlias}': {copyEx.Message} — FSR 4 may fall back to FSR 3");
                    continue;
                }
            }

            if (!manifest.InstalledDirectories.Contains(relativeAlias, StringComparer.OrdinalIgnoreCase))
                manifest.InstalledDirectories.Add(relativeAlias);
        }
    }
}
