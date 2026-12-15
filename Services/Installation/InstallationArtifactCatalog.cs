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
using System.Threading;
using OptiscalerClient.Helpers;
using OptiscalerClient.Services;

namespace OptiscalerClient.Services.Installation;

/// <summary>
/// The artifact names shared by the install, uninstall and residual-cleanup paths. A single
/// catalog keeps "what belongs to us" from drifting between those three operations.
/// </summary>
public static class InstallationArtifactCatalog
{
    public const string BackupFolderName = "OptiScalerBackup"; // kept for legacy uninstall fallback
    public const string ManifestFileName = "optiscaler_manifest.json";
    public const string AgilitySdkDirectoryName = "D3D12_OptiScaler";

    public static readonly string[] KnownOptiscalerArtifacts =
    {
        // OptiScaler core
        "OptiScaler.ini", "OptiScaler.log", "OptiScaler.dll",
        "setup_linux.sh", "setup_windows.bat",
        "!! README_EXTRACT ALL FILES TO GAME FOLDER !!.txt",
        // "dxgi.dll", "winmm.dll", "d3d12.dll", "dbghelp.dll",
        // "version.dll", "wininet.dll", "winhttp.dll",
        // "nvngx.dll", "libxess.dll", "amdxcffx64.dll",
        // Fakenvapi
        "nvapi64.dll", "fakenvapi.ini", "fakenvapi.log", "fakenvapi.dll",
        // NukemFG
        "dlssg_to_fsr3_amd_is_better.dll",
        // FSR 4 mod DLLs (name changed between releases, plus FidelityFX SDK 2.0+ split-effect DLLs)
        Fsr4Int8DllHelper.LegacyFileName,
        Fsr4Int8DllHelper.CurrentFileName,
        Fsr4Int8DllHelper.RadianceCacheFileName,
        Fsr4Int8DllHelper.LoaderFileName,
        Fsr4Int8DllHelper.FrameGenerationFileName,
        Fsr4Int8DllHelper.DenoiserFileName,
        // ASI plugins we install into plugins\ (InstallAsiPlugin, AMD-NR-bridge). Only these files
        // are ours: plugins\ is shared with other mod loaders (Cyberpunk's CET lives there).
        // Path.Combine, not "plugins\\...": a literal backslash never matches a file on Linux.
        Path.Combine("plugins", "OptiPatcher.asi"),
        Path.Combine("plugins", "XeFGUnlock.asi"),
        Path.Combine("plugins", AmdNrBridgeService.BridgeAsiFileName)
    };

    // Derived from the artifact list so adding a new .asi plugin keeps the plugins-folder
    // cleanup decision (InstallationManifestHelper) in sync.
    public static readonly string[] KnownPluginAsiFileNames = KnownOptiscalerArtifacts
        .Where(a => string.Equals(Path.GetDirectoryName(a), "plugins", StringComparison.OrdinalIgnoreCase))
        .Select(Path.GetFileName)
        .Where(name => name != null)
        .Select(name => name!)
        .ToArray();

    public static readonly string[] KnownOptiscalerDirectories =
    {
        "D3D12_Optiscaler",
        "Licenses",
        // Not "plugins": other mods share it. Our .asi files are removed through
        // KnownOptiscalerArtifacts, then the folder only if empty (RemovePluginsDirIfEmpty).
        // HelixSR drop-in folders (must be removed on uninstall so no residue remains)
        "HelixSR",
        "HLX-FSR4",
        // Nightly's dependency-DLL folder (OptiScaler.ini's default OptiDllPath=.\OptiScaler),
        // also used by this client for Streamline (OptiScaler/streamline/) and the DLSS Enabler
        // headless DLL. Directory.CreateDirectory in those install steps creates "OptiScaler"
        // recursively, but the manifest only ever records the deepest leaf path, so this
        // unconditional entry is what keeps the intermediate folder from surviving uninstall.
        "OptiScaler",
    };

    // Sensitive files that OptiScaler may place in the game folder but that could also
    // be native game files. Exposed publicly so the UI can present them as opt-in checkboxes.
    public static readonly string[] SensitiveArtifacts =
    {
        "amd_fidelityfx_dx12.dll",
        "amd_fidelityfx_framegeneration_dx12.dll",
        "amd_fidelityfx_vk.dll",
        "dxgi.dll",
        "libxell.dll",
        "libxess.dll",
        "libxess_dx11.dll",
        "libxess_fg.dll",
    };

    // Files tracked specifically for backup purposes if they exist in the game folder.
    public static readonly string[] CriticalFiles =
        { "dxgi.dll", "version.dll", "winmm.dll", "nvngx.dll", "nvngx_dlssg.dll", "libxess.dll" };

    /// <summary>Proxy DLL names OptiScaler can be loaded through. Kept separate from
    /// <see cref="CriticalFiles"/>: that list is a watch list for the pre-install snapshot and
    /// includes runtimes that are NOT OptiScaler itself.</summary>
    public static readonly string[] ProxyDllNames =
        { "dxgi.dll", "version.dll", "winmm.dll", "d3d12.dll", "dbghelp.dll", "winhttp.dll", "wininet.dll" };

    /// <summary>FidelityFX DLLs a game with native FSR may ship in its root, shadowing the copies
    /// a subfolder-layout package installs into "OptiScaler\" (Step 2.05).</summary>
    public static readonly string[] ShadowableFfxFileNames =
        Fsr4Int8DllHelper.KnownFileNames.Append("amd_fidelityfx_dx12.dll").ToArray();

    /// <summary>Never redistributed: NVIDIA-derived DLSS Neural Rendering weights.</summary>
    public static readonly string[] RedistributionRestrictedFileNames = { "dlssnr_on_amd_weights.bin" };
}

/// <summary>
/// Filesystem primitives shared by the install steps and the legacy facade methods. Reuses
/// <see cref="DownloadIntegrity"/> and <see cref="SafePath"/> instead of reimplementing them.
/// </summary>
public static class InstallationFileOps
{
    public static string? ComputeSha256(string filePath)
    {
        try { return DownloadIntegrity.ComputeSha256(filePath); }
        catch { return null; }
    }

    /// <summary>True when <paramref name="path"/> is a symlink — including a dangling one, which
    /// only <see cref="FileInfo.LinkTarget"/> reports.</summary>
    public static bool IsLink(string path)
    {
        try { return new FileInfo(path).LinkTarget != null; }
        catch (Exception ex)
        {
            AppServices.Diagnostics.Log($"[Install] Could not probe '{path}' for a link target: {ex.Message}");
            return false;
        }
    }

    private static bool TryReadPeLatin1(string path, out string text)
    {
        text = string.Empty;
        try
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length < 2 || bytes[0] != 'M' || bytes[1] != 'Z')
                return false;

            text = System.Text.Encoding.Latin1.GetString(bytes);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>OptiScaler binaries always embed the literal ASCII "OptiScaler" (banner, log, INI
    /// names). Detecting it prevents an existing manual OptiScaler proxy DLL from being misclassified
    /// as ReShade or backed up as an original game file.</summary>
    public static bool LooksLikeOptiScalerDll(string path)
        => TryReadPeLatin1(path, out var text) &&
           text.Contains("OptiScaler", StringComparison.Ordinal);

    /// <summary>ReShade binaries always embed the literal ASCII "ReShade"; a raw Latin1 byte scan
    /// is a dependency-free way to distinguish an existing ReShade from a game's own dxgi.dll.
    /// Rejects OptiScaler binaries, which also contain "ReShade" strings for plugin support.</summary>
    public static bool LooksLikeReshadeDll(string path)
        => TryReadPeLatin1(path, out var text) &&
           text.Contains("ReShade", StringComparison.Ordinal) &&
           !text.Contains("OptiScaler", StringComparison.Ordinal);

    /// <summary>Deletes a file, retrying briefly on a sharing violation (the game may still hold a
    /// handle on its proxy DLL just after its window closes).</summary>
    public static void DeleteFileWithRetry(string path, int maxAttempts = 6, int delayMs = 150)
    {
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try { File.Delete(path); return; }
            catch (Exception ex) when (attempt < maxAttempts && IsLikelySharingViolation(ex)) { Thread.Sleep(delayMs); }
        }
    }

    public static void DeleteDirectoryWithRetry(string path, bool recursive, int maxAttempts = 6, int delayMs = 150)
    {
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            try { Directory.Delete(path, recursive); return; }
            catch (Exception ex) when (attempt < maxAttempts && IsLikelySharingViolation(ex)) { Thread.Sleep(delayMs); }
        }
    }

    private static bool IsLikelySharingViolation(Exception ex) => ex is IOException or UnauthorizedAccessException;

    public static bool TryDeleteFileIfExists(string fullPath)
    {
        try
        {
            if (!File.Exists(fullPath))
                return false;
            File.Delete(fullPath);
            return true;
        }
        catch { return false; }
    }

    /// <summary>Restores one manifest-supplied path; both sides are validated with SafePath so a
    /// tampered manifest can never write outside the game folder.</summary>
    public static bool TryRestoreFromBackup(string gameDir, string backupDir, string relativePath, string? backupRelativePath)
    {
        try
        {
            var effectiveBackupRelative = string.IsNullOrWhiteSpace(backupRelativePath)
                ? relativePath
                : backupRelativePath;

            if (!SafePath.TryResolveUnderRootWithoutLinks(backupDir, effectiveBackupRelative, out var backupPath) ||
                !SafePath.TryResolveUnderRootWithoutLinks(gameDir, relativePath, out var destinationPath))
                return false;
            if (!File.Exists(backupPath))
                return false;

            var destinationDir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(destinationDir) && !Directory.Exists(destinationDir))
                Directory.CreateDirectory(destinationDir);

            File.Copy(backupPath!, destinationPath!, overwrite: true);
            return true;
        }
        catch { return false; }
    }
}
