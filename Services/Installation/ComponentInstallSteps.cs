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
using System.Threading;
using System.Threading.Tasks;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services.Installation;

/// <summary>One ordered mutation of an install transaction. Steps are stateless: all state lives
/// in <see cref="InstallationContext"/>, so a test can insert a failing step at any point.</summary>
public interface IComponentInstallStep
{
    string Name { get; }
    Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken);
}

public static class InstallationStepNames
{
    public const string Prepare = "prepare";
    public const string MainDll = "main-dll";
    public const string AdditionalFiles = "additional-files";
    public const string ShadowedFfx = "shadowed-ffx";
    public const string AgilityAlias = "agility-alias";
    public const string Streamline = "streamline";
    public const string DlssEnabler = "dlss-enabler";
    public const string ProfileIni = "profile-ini";
    public const string RenoDx = "renodx";
    public const string Fakenvapi = "fakenvapi";
    public const string NukemFg = "nukem-fg";
    public const string FinalIniLayers = "final-ini-layers";
    public const string Commit = "commit";
}

/// <summary>The production step order. The INI layers are deliberately ordered: profile (2.5),
/// component adjustments (2.6/3/4), then the game-specific final patch.</summary>
public static class InstallationSteps
{
    public static IReadOnlyList<IComponentInstallStep> CreateDefault() => new IComponentInstallStep[]
    {
        new PrepareInstallStep(),
        new MainDllStep(),
        new AdditionalFilesStep(),
        new ShadowedFfxStep(),
        new AgilityAliasStep(),
        new StreamlineStep(),
        new DlssEnablerStep(),
        new ProfileIniStep(),
        new RenoDxStep(),
        new FakenvapiStep(),
        new NukemFgStep(),
        new FinalIniLayersStep(),
        new CommitInstallStep()
    };
}

public sealed class PrepareInstallStep : IComponentInstallStep
{
    public string Name => InstallationStepNames.Prepare;
    public async Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken) =>
        await context.Cleaner.PrepareAsync(context, cancellationToken).ConfigureAwait(false);
}

public sealed class MainDllStep : IComponentInstallStep
{
    public string Name => InstallationStepNames.MainDll;

    public Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var plan = context.Plan;
        var gameDir = context.GameDir;
        var manifest = context.Manifest;
        var cacheFiles = context.CacheFiles;
        var journal = context.Journal;

        // Resolved by explicit priority rather than by whichever candidate the directory listing
        // reaches first: libxess.dll used to win over OptiScaler.dll and crash games as dxgi.dll.
        context.MainDllPath =
            InstallationManifestHelper.FindCacheFile(cacheFiles, "OptiScaler.dll")
            ?? InstallationManifestHelper.FindCacheFile(cacheFiles, "nvngx.dll")
            ?? cacheFiles.FirstOrDefault(f =>
                InstallationArtifactCatalog.ProxyDllNames.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase));

        if (context.MainDllPath != null)
            AppServices.Diagnostics.Log($"[Install] Found main OptiScaler DLL: {Path.GetFileName(context.MainDllPath)}");

        // No recognizable DLL — still not corrupt if it at least carries OptiScaler.ini (e.g. a
        // config-only test package). Step 1 then leaves whatever is at injectionDllPath untouched.
        bool hasOptiScalerIni = context.MainDllPath == null && cacheFiles.Any(f =>
            Path.GetFileName(f).Equals("OptiScaler.ini", StringComparison.OrdinalIgnoreCase));

        if (context.MainDllPath == null && !hasOptiScalerIni)
            throw new Exception("Installation failed because the downloaded package is corrupt or incomplete (missing OptiScaler.dll). Please go to Settings -> Manage Cache, delete this version, and try the installation again.");

        var injectionDllPath = Path.Combine(gameDir, plan.InjectionDllName);
        if (context.MainDllPath != null)
        {
            AppServices.Diagnostics.Log($"[Install] Installing main DLL as: {plan.InjectionDllName}");
            var injectionExisted = File.Exists(injectionDllPath);

            bool injIsOriginal = context.PriorBackedUpOriginals.Contains(plan.InjectionDllName);
            bool injIsOptiCreated = context.PriorCreatedByOptiScaler.Contains(plan.InjectionDllName);
            string? injectionPreHash = null;

            // An existing manual OptiScaler install at the injection DLL name (e.g. version.dll)
            // contains "ReShade" strings for plugin support. Treat it as OptiScaler-managed so it
            // is neither preserved as ReShade64.dll (double OptiScaler crash) nor backed up as an
            // original game file.
            if (injectionExisted && !injIsOriginal && !injIsOptiCreated &&
                InstallationFileOps.LooksLikeOptiScalerDll(injectionDllPath))
            {
                injIsOptiCreated = true;
                AppServices.Diagnostics.Log($"[Install] Detected an existing manual OptiScaler DLL at '{plan.InjectionDllName}' — replacing without treating it as ReShade or an original game file");
            }

            // Always check — not just when RenoDX is selected — because OptiScaler and ReShade
            // both default to the same proxy DLL name. Preserving ReShade as ReShade64.dll is the
            // fix documented on OptiScaler's wiki for this collision.
            if (injectionExisted && !injIsOriginal && !injIsOptiCreated &&
                InstallationFileOps.LooksLikeReshadeDll(injectionDllPath))
            {
                var reshade64Path = Path.Combine(gameDir, "ReShade64.dll");
                if (!File.Exists(reshade64Path))
                {
                    try
                    {
                        journal.CaptureFile("ReShade64.dll");
                        File.Copy(injectionDllPath, reshade64Path);
                        manifest.InstalledFiles.Add("ReShade64.dll");
                        InstallationManifestHelper.TrackManifestFileMutation(
                            manifest,
                            relativePath: "ReShade64.dll",
                            existedBefore: false,
                            preInstallHash: null,
                            postInstallHash: InstallationFileOps.ComputeSha256(reshade64Path));
                        context.PreservedReshadeAsReshade64 = true;
                        AppServices.Diagnostics.Log($"[Install] Detected an existing ReShade at '{plan.InjectionDllName}' — preserved it as ReShade64.dll before overwriting");
                    }
                    catch (Exception ex)
                    {
                        AppServices.Diagnostics.Log($"[Install] Failed to preserve existing ReShade as ReShade64.dll: {ex.Message}");
                    }
                }
            }

            if (injectionExisted && !injIsOriginal && !injIsOptiCreated)
            {
                injectionPreHash = InstallationFileOps.ComputeSha256(injectionDllPath);
                context.Backups.BackupFile(context.StoreKey, gameDir, plan.InjectionDllName);
                manifest.BackedUpFiles.Add(plan.InjectionDllName);
                AppServices.Diagnostics.Log($"[Install] Backed up existing file: {plan.InjectionDllName}");
            }

            journal.CaptureFile(plan.InjectionDllName);
            File.Copy(context.MainDllPath, injectionDllPath, true);
            manifest.InstalledFiles.Add(plan.InjectionDllName);
            InstallationManifestHelper.TrackManifestFileMutation(
                manifest,
                relativePath: plan.InjectionDllName,
                existedBefore: injectionExisted && !injIsOptiCreated,
                preInstallHash: injectionPreHash,
                postInstallHash: InstallationFileOps.ComputeSha256(injectionDllPath));
            AppServices.Diagnostics.Log("[Install] Installed main OptiScaler DLL");
        }
        else
        {
            AppServices.Diagnostics.Log($"[Install] No OptiScaler DLL in package — leaving '{plan.InjectionDllName}' untouched, installing config/extra files only");
        }

        return Task.CompletedTask;
    }
}

public sealed class AdditionalFilesStep : IComponentInstallStep
{
    public string Name => InstallationStepNames.AdditionalFiles;

    public Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var gameDir = context.GameDir;
        var manifest = context.Manifest;
        var journal = context.Journal;
        var cachePath = context.Plan.CachePath;

        AppServices.Diagnostics.Log("[Install] Copying additional files...");
        var additionalFileCount = 0;

        foreach (var sourcePath in context.CacheFiles)
        {
            var fileName = Path.GetFileName(sourcePath);

            // Skip the main OptiScaler DLL — already handled by Step 1.
            if (string.Equals(sourcePath, context.MainDllPath, StringComparison.OrdinalIgnoreCase))
                continue;

            // Never redistribute someone else's NVIDIA-derived weights.
            if (InstallationArtifactCatalog.RedistributionRestrictedFileNames.Contains(fileName, StringComparer.OrdinalIgnoreCase))
            {
                AppServices.Diagnostics.Log($"[Install] Skipped redistribution-restricted file from package: {fileName}");
                continue;
            }

            var relativePath = Path.GetRelativePath(cachePath, sourcePath);
            var destPath = Path.Combine(gameDir, relativePath);
            var destDir = Path.GetDirectoryName(destPath);

            if (destDir != null && !Directory.Exists(destDir))
            {
                journal.CaptureDirectoryChain(destDir);
                Directory.CreateDirectory(destDir);
                AppServices.Diagnostics.Log($"[Install] Created directory: {Path.GetRelativePath(gameDir, destDir)}");

                var relativeDir = Path.GetRelativePath(gameDir, destDir);
                if (!manifest.InstalledDirectories.Contains(relativeDir))
                    manifest.InstalledDirectories.Add(relativeDir);
            }

            bool existedBefore = File.Exists(destPath);
            bool fileIsOriginal = context.PriorBackedUpOriginals.Contains(relativePath);
            bool fileIsOptiCreated = context.PriorCreatedByOptiScaler.Contains(relativePath);
            string? preHash = null;
            if (existedBefore && !fileIsOriginal && !fileIsOptiCreated)
            {
                preHash = InstallationFileOps.ComputeSha256(destPath);
                context.Backups.BackupFile(context.StoreKey, gameDir, relativePath);
                manifest.BackedUpFiles.Add(relativePath);
                AppServices.Diagnostics.Log($"[Install] Backed up existing file: {relativePath}");
            }

            journal.CaptureFile(relativePath);
            File.Copy(sourcePath, destPath, true);
            manifest.InstalledFiles.Add(relativePath);
            InstallationManifestHelper.TrackManifestFileMutation(
                manifest,
                relativePath: relativePath,
                existedBefore: existedBefore && !fileIsOptiCreated,
                preInstallHash: (!fileIsOriginal && !fileIsOptiCreated) ? preHash : null,
                postInstallHash: InstallationFileOps.ComputeSha256(destPath));
            additionalFileCount++;
        }

        AppServices.Diagnostics.Log($"[Install] Copied {additionalFileCount} additional files");
        return Task.CompletedTask;
    }
}

public sealed class ShadowedFfxStep : IComponentInstallStep
{
    public string Name => InstallationStepNames.ShadowedFfx;

    public Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var gameDir = context.GameDir;
        var manifest = context.Manifest;
        var journal = context.Journal;

        // Packages with the "OptiScaler\" subfolder layout put their FidelityFX DLLs there and
        // never touch the game root — but games with native FSR ship their own copy next to the
        // exe. Replace (with backup, restored on uninstall) only root copies the game has.
        var packageSubfolder = Path.Combine(context.Plan.CachePath, "OptiScaler");
        if (Directory.Exists(packageSubfolder))
        {
            foreach (var ffxName in InstallationArtifactCatalog.ShadowableFfxFileNames)
            {
                var sourcePath = Path.Combine(packageSubfolder, ffxName);
                var rootPath = Path.Combine(gameDir, ffxName);
                if (!File.Exists(sourcePath) || !File.Exists(rootPath))
                    continue;

                var preHash = InstallationFileOps.ComputeSha256(rootPath);
                context.Backups.BackupFile(context.StoreKey, gameDir, ffxName);
                manifest.BackedUpFiles.Add(ffxName);

                journal.CaptureFile(ffxName);
                File.Copy(sourcePath, rootPath, true);
                manifest.InstalledFiles.Add(ffxName);
                InstallationManifestHelper.TrackManifestFileMutation(
                    manifest,
                    relativePath: ffxName,
                    existedBefore: true,
                    preInstallHash: preHash,
                    postInstallHash: InstallationFileOps.ComputeSha256(rootPath));
                AppServices.Diagnostics.Log($"[Install] Replaced game's own {ffxName} in root with the package's version (subfolder layout)");
            }
        }

        return Task.CompletedTask;
    }
}

public sealed class AgilityAliasStep : IComponentInstallStep
{
    public string Name => InstallationStepNames.AgilityAlias;

    public Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        context.Layout.EnsureAgilitySdkCasingAlias(context.GameDir, context.Manifest, context.Journal);
        return Task.CompletedTask;
    }
}

public sealed class StreamlineStep : IComponentInstallStep
{
    public string Name => InstallationStepNames.Streamline;

    public Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var plan = context.Plan;
        if (!plan.InstallStreamline) return Task.CompletedTask;

        if (string.IsNullOrWhiteSpace(plan.StreamlineCachePath) || !Directory.Exists(plan.StreamlineCachePath))
            throw new DirectoryNotFoundException("The Streamline runtime this Frame Generation setup needs was not downloaded. Retry the install; the client downloads it automatically.");

        var gameDir = context.GameDir;
        var manifest = context.Manifest;
        var streamlineFiles = Directory.GetFiles(plan.StreamlineCachePath, "*.dll", SearchOption.AllDirectories);
        if (streamlineFiles.Length == 0 || !File.Exists(Path.Combine(plan.StreamlineCachePath, "sl.common.dll")))
            throw new InvalidDataException("The downloaded Streamline runtime is incomplete. Delete it from Settings > Cache management and retry the install.");

        var streamlineTargetRoot = Path.Combine(context.Layout.ResolveExtrasRootInstance(gameDir), "streamline");
        var streamlineFileCount = 0;
        foreach (var sourcePath in streamlineFiles)
        {
            var sourceRelativePath = Path.GetRelativePath(plan.StreamlineCachePath, sourcePath);
            var destinationPath = Path.Combine(streamlineTargetRoot, sourceRelativePath);
            var relativePath = Path.GetRelativePath(gameDir, destinationPath);
            var destinationDirectory = Path.GetDirectoryName(destinationPath);

            if (!string.IsNullOrEmpty(destinationDirectory) && !Directory.Exists(destinationDirectory))
            {
                context.Journal.CaptureDirectoryChain(destinationDirectory);
                Directory.CreateDirectory(destinationDirectory);
                var relativeDirectory = Path.GetRelativePath(gameDir, destinationDirectory);
                if (!manifest.InstalledDirectories.Contains(relativeDirectory, StringComparer.OrdinalIgnoreCase))
                    manifest.InstalledDirectories.Add(relativeDirectory);
            }

            var existedBefore = File.Exists(destinationPath);
            var fileIsOriginal = context.PriorBackedUpOriginals.Contains(relativePath);
            var fileIsOptiCreated = context.PriorCreatedByOptiScaler.Contains(relativePath);
            string? preHash = null;
            if (existedBefore && !fileIsOriginal && !fileIsOptiCreated)
            {
                preHash = InstallationFileOps.ComputeSha256(destinationPath);
                context.Backups.BackupFile(context.StoreKey, gameDir, relativePath);
                manifest.BackedUpFiles.Add(relativePath);
                AppServices.Diagnostics.Log($"[Install] Backed up existing Streamline file: {relativePath}");
            }

            context.Journal.CaptureFile(relativePath);
            File.Copy(sourcePath, destinationPath, overwrite: true);
            manifest.InstalledFiles.Add(relativePath);
            InstallationManifestHelper.TrackManifestFileMutation(
                manifest,
                relativePath: relativePath,
                existedBefore: existedBefore && !fileIsOptiCreated,
                preInstallHash: (!fileIsOriginal && !fileIsOptiCreated) ? preHash : null,
                postInstallHash: InstallationFileOps.ComputeSha256(destinationPath));
            streamlineFileCount++;
        }

        manifest.ExpectedFinalMarkers.Add(Path.GetRelativePath(gameDir, Path.Combine(streamlineTargetRoot, "sl.common.dll")));
        manifest.IncludesStreamline = true;
        AppServices.Diagnostics.Log($"[Install] Installed {streamlineFileCount} Streamline runtime DLL(s)");
        return Task.CompletedTask;
    }
}

public sealed class DlssEnablerStep : IComponentInstallStep
{
    public string Name => InstallationStepNames.DlssEnabler;

    public Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var plan = context.Plan;
        if (!plan.InstallDlssEnabler) return Task.CompletedTask;

        var gameDir = context.GameDir;
        var manifest = context.Manifest;
        var dlssEnablerSourceFile = Path.Combine(plan.DlssEnablerCachePath, "dlss-enabler-headless.dll");
        if (string.IsNullOrWhiteSpace(plan.DlssEnablerCachePath) || !File.Exists(dlssEnablerSourceFile))
            throw new FileNotFoundException("The cached DLSS Enabler DLL is not available.");

        var destinationPath = Path.Combine(context.Layout.ResolveExtrasRootInstance(gameDir), "dlss-enabler-headless.dll");
        var relativePath = Path.GetRelativePath(gameDir, destinationPath);
        var destinationDirectory = Path.GetDirectoryName(destinationPath);

        if (!string.IsNullOrEmpty(destinationDirectory) && !Directory.Exists(destinationDirectory))
        {
            context.Journal.CaptureDirectoryChain(destinationDirectory);
            Directory.CreateDirectory(destinationDirectory);
            var relativeDirectory = Path.GetRelativePath(gameDir, destinationDirectory);
            if (!manifest.InstalledDirectories.Contains(relativeDirectory, StringComparer.OrdinalIgnoreCase))
                manifest.InstalledDirectories.Add(relativeDirectory);
        }

        var existedBefore = File.Exists(destinationPath);
        var fileIsOriginal = context.PriorBackedUpOriginals.Contains(relativePath);
        var fileIsOptiCreated = context.PriorCreatedByOptiScaler.Contains(relativePath);
        string? preHash = null;
        if (existedBefore && !fileIsOriginal && !fileIsOptiCreated)
        {
            preHash = InstallationFileOps.ComputeSha256(destinationPath);
            context.Backups.BackupFile(context.StoreKey, gameDir, relativePath);
            manifest.BackedUpFiles.Add(relativePath);
            AppServices.Diagnostics.Log($"[Install] Backed up existing DLSS Enabler file: {relativePath}");
        }

        context.Journal.CaptureFile(relativePath);
        File.Copy(dlssEnablerSourceFile, destinationPath, overwrite: true);
        manifest.InstalledFiles.Add(relativePath);
        InstallationManifestHelper.TrackManifestFileMutation(
            manifest,
            relativePath: relativePath,
            existedBefore: existedBefore && !fileIsOptiCreated,
            preInstallHash: (!fileIsOriginal && !fileIsOptiCreated) ? preHash : null,
            postInstallHash: InstallationFileOps.ComputeSha256(destinationPath));

        manifest.IncludesDlssEnabler = true;
        AppServices.Diagnostics.Log("[Install] Installed DLSS Enabler headless DLL");
        return Task.CompletedTask;
    }
}

public sealed class ProfileIniStep : IComponentInstallStep
{
    public string Name => InstallationStepNames.ProfileIni;

    public Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var plan = context.Plan;
        var gameDir = context.GameDir;
        var ini = context.Ini;
        var effectiveProfile = context.EffectiveProfile;

        // Recorded before the write so a failed write shows up in VerifyIniSettings instead of
        // only in the debug log.
        ini.ResetExpectedAtPath(Path.Combine(gameDir, "OptiScaler.ini"),
            effectiveProfile != null && effectiveProfile.IniSettings.Count > 0 ? effectiveProfile.IniSettings : null);
        if (effectiveProfile != null && effectiveProfile.IniSettings.Count > 0)
        {
            try
            {
                context.Journal.CaptureFile("OptiScaler.ini");
                AppServices.Profiles.WriteOptiScalerIniToFile(gameDir, effectiveProfile);
                AppServices.Diagnostics.Log($"[Install] Generated OptiScaler.ini from profile: {effectiveProfile.Name}");
            }
            catch (Exception ex)
            {
                AppServices.Diagnostics.Log($"[Install] Warning: Failed to generate OptiScaler.ini from profile: {ex.Message}");
            }
        }
        else if (effectiveProfile != null && effectiveProfile.Name == "Default")
        {
            AppServices.Diagnostics.Log("[Install] Using Default profile - OptiScaler will use its default configuration");
        }

        // FSR 4.1.1+ does its own internal whitelist check; re-force the four keys here for games
        // that already carry the Current extras DLL, so reconfiguring a profile can't silently
        // disable FSR 4 Swap.
        var existingExtrasDll = Fsr4Int8DllHelper.FindIn(gameDir);
        if (existingExtrasDll != null && !plan.IsRdna4 &&
            string.Equals(Path.GetFileName(existingExtrasDll), Fsr4Int8DllHelper.CurrentFileName, StringComparison.OrdinalIgnoreCase))
        {
            context.Journal.CaptureFile("OptiScaler.ini");
            InstallationComponentSettings.ConfigureFsr4IntFallback(ini, context.Layout, gameDir, plan.IsRdna4, plan.IsRdna2);
            AppServices.Diagnostics.Log("[Install] Re-applied FSR 4 Swap forcing keys after profile write (Current extras DLL already present)");
        }

        // Spoofing override is applied unconditionally — "auto" is a real, valid value.
        InstallationComponentSettings.ApplySpoofing(ini, context.Layout, plan.Game, plan.DxgiSpoofing, gameDir);

        // Info-level log keys: only fills in "auto"; an explicit profile value is left alone.
        var currentIni = InstallationIniEditor.ReadIni(context.Layout.ResolveOptiScalerIniPathInstance(gameDir));
        if (InstallationIniEditor.IsAutoOrMissing(currentIni, "Log", "LogToFile"))
        {
            ini.Modify(gameDir, "LogToFile", "true", "Log");
            if (InstallationIniEditor.IsAutoOrMissing(currentIni, "Log", "LogLevel"))
                ini.Modify(gameDir, "LogLevel", "2", "Log");
        }

        return Task.CompletedTask;
    }
}

public sealed class RenoDxStep : IComponentInstallStep
{
    public string Name => InstallationStepNames.RenoDx;

    public Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var plan = context.Plan;
        if (!plan.InstallRenodx && !context.PreservedReshadeAsReshade64) return Task.CompletedTask;

        var gameDir = context.GameDir;
        var manifest = context.Manifest;

        if (plan.InstallRenodx)
        {
            // renodxAddonCachePath is the path to the cached FILE itself, not a directory.
            if (string.IsNullOrWhiteSpace(plan.RenodxAddonCachePath) || !File.Exists(plan.RenodxAddonCachePath))
                throw new FileNotFoundException("The RenoDX addon is required for this installation but is not available in the local cache.");

            var relativePath = Path.GetFileName(plan.RenodxAddonCachePath);
            var destinationPath = Path.Combine(gameDir, relativePath);
            var existedBefore = File.Exists(destinationPath);
            var fileIsOriginal = context.PriorBackedUpOriginals.Contains(relativePath);
            var fileIsOptiCreated = context.PriorCreatedByOptiScaler.Contains(relativePath);
            string? preHash = null;
            if (existedBefore && !fileIsOriginal && !fileIsOptiCreated)
            {
                preHash = InstallationFileOps.ComputeSha256(destinationPath);
                context.Backups.BackupFile(context.StoreKey, gameDir, relativePath);
                manifest.BackedUpFiles.Add(relativePath);
                AppServices.Diagnostics.Log($"[Install] Backed up existing RenoDX file: {relativePath}");
            }

            context.Journal.CaptureFile(relativePath);
            File.Copy(plan.RenodxAddonCachePath, destinationPath, overwrite: true);
            manifest.InstalledFiles.Add(relativePath);
            InstallationManifestHelper.TrackManifestFileMutation(
                manifest,
                relativePath: relativePath,
                existedBefore: existedBefore && !fileIsOptiCreated,
                preInstallHash: (!fileIsOriginal && !fileIsOptiCreated) ? preHash : null,
                postInstallHash: InstallationFileOps.ComputeSha256(destinationPath));

            manifest.IncludesRenodx = true;
            manifest.RenodxAddonFileName = relativePath;
            AppServices.Diagnostics.Log($"[Install] Installed RenoDX addon '{relativePath}'");
        }

        // Runs AFTER the profile write: LoadReshade is a narrow patch over the INI the profile
        // just wrote, so it can never be clobbered by (or clobber) the profile's own values.
        if (plan.InstallRenodx || context.PreservedReshadeAsReshade64)
            context.Ini.Modify(gameDir, "LoadReshade", "true", "Plugins");

        return Task.CompletedTask;
    }
}

public sealed class FakenvapiStep : IComponentInstallStep
{
    public string Name => InstallationStepNames.Fakenvapi;

    public Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var plan = context.Plan;
        if (!plan.ShouldInstallFakenvapi) return Task.CompletedTask;

        if (string.IsNullOrWhiteSpace(plan.FakenvapiCachePath) || !Directory.Exists(plan.FakenvapiCachePath))
            throw new DirectoryNotFoundException("Fakenvapi is required for this installation but is not available in the local cache.");

        AppServices.Diagnostics.Log("[Install] Installing Fakenvapi...");
        var fakeFiles = Directory.GetFiles(plan.FakenvapiCachePath, "*.*", SearchOption.AllDirectories);
        var fakeFileCount = 0;

        foreach (var sourcePath in fakeFiles)
        {
            var fileName = Path.GetFileName(sourcePath);

            // Current Fakenvapi releases use fakenvapi.dll; nvapi64.dll was the legacy loader name.
            if (fileName.Equals("fakenvapi.dll", StringComparison.OrdinalIgnoreCase) ||
                fileName.Equals("fakenvapi.ini", StringComparison.OrdinalIgnoreCase))
            {
                var destPath = Path.Combine(context.GameDir, fileName);

                InstallationFileCopier.InstallFileWithBackupTracking(
                    context.Backups, context.Manifest, context.StoreKey, context.GameDir, sourcePath, destPath, fileName,
                    context.Journal, context.PriorBackedUpOriginals, context.PriorCreatedByOptiScaler);
                fakeFileCount++;
                AppServices.Diagnostics.Log($"[Install] Installed Fakenvapi file: {fileName}");
            }
        }

        AppServices.Diagnostics.Log($"[Install] Installed {fakeFileCount} Fakenvapi files");
        if (fakeFileCount > 0)
        {
            context.Manifest.IncludesFakenvapi = true;
            context.Manifest.ExpectedFinalMarkers.Add("fakenvapi.dll");
        }
        else
        {
            throw new Exception("Installation failed because the Fakenvapi package is corrupt or incomplete.");
        }

        return Task.CompletedTask;
    }
}

public sealed class NukemFgStep : IComponentInstallStep
{
    public string Name => InstallationStepNames.NukemFg;

    public Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var plan = context.Plan;
        if (!plan.InstallNukemFG || string.IsNullOrEmpty(plan.NukemFGCachePath) || !Directory.Exists(plan.NukemFGCachePath))
            return Task.CompletedTask;

        var gameDir = context.GameDir;
        var manifest = context.Manifest;
        AppServices.Diagnostics.Log("[Install] Installing NukemFG...");
        var nukemFiles = Directory.GetFiles(plan.NukemFGCachePath, "*.*", SearchOption.AllDirectories);
        var nukemFileCount = 0;

        foreach (var sourcePath in nukemFiles)
        {
            var fileName = Path.GetFileName(sourcePath);

            // ONLY copy dlssg_to_fsr3_amd_is_better.dll — nvngx.dll breaks the mod.
            if (fileName.Equals("dlssg_to_fsr3_amd_is_better.dll", StringComparison.OrdinalIgnoreCase))
            {
                var destPath = Path.Combine(gameDir, fileName);

                InstallationFileCopier.InstallFileWithBackupTracking(
                    context.Backups, manifest, context.StoreKey, gameDir, sourcePath, destPath, fileName,
                    context.Journal, context.PriorBackedUpOriginals, context.PriorCreatedByOptiScaler);
                nukemFileCount++;
                AppServices.Diagnostics.Log($"[Install] Installed NukemFG file: {fileName}");

                // Wire NukemFG as both FG input and output — but only if the game actually ships
                // native DLSS Frame Generation (FGInput=nukems "Requires DLSSG in the game").
                if (!string.IsNullOrEmpty(plan.Game.DlssFrameGenVersion))
                {
                    context.Journal.CaptureFile("OptiScaler.ini");
                    context.Ini.Modify(gameDir, "Enabled", "true", "FrameGen");
                    var usesNightlySchema = FrameGenerationConfigurationService.UsesNightlyFrameGenerationSchema(plan.OptiscalerVersion);
                    context.Ini.Modify(gameDir, "FGInput", usesNightlySchema ? "nvngxfg" : "nukems", "FrameGen");
                    context.Ini.Modify(gameDir, "FGOutput", usesNightlySchema ? "nvngxfg" : "nukems", "FrameGen");
                    if (usesNightlySchema)
                        context.Ini.Modify(gameDir, "FGNvngxReplacement", "Nukems", "FrameGen");
                    AppServices.Diagnostics.Log("[Install] Modified OptiScaler.ini [FrameGen] for NukemFG");
                }
                else
                {
                    AppServices.Diagnostics.Log("[Install] Skipped forcing [FrameGen] for NukemFG — no native DLSS Frame Generation (nvngx_dlssg.dll) detected in game folder, FGInput=nukems would never trigger");
                }
            }
        }

        AppServices.Diagnostics.Log($"[Install] Installed {nukemFileCount} NukemFG files");
        if (nukemFileCount > 0)
        {
            manifest.IncludesNukemFG = true;
            manifest.ExpectedFinalMarkers.Add("dlssg_to_fsr3_amd_is_better.dll");
        }
        else
        {
            throw new Exception("Installation failed because the NukemFG package is corrupt or incomplete.");
        }

        return Task.CompletedTask;
    }
}

public sealed class FinalIniLayersStep : IComponentInstallStep
{
    public string Name => InstallationStepNames.FinalIniLayers;

    public Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var plan = context.Plan;
        var gameDir = context.GameDir;

        // This is deliberately the final INI layer: the selected profile was written in step
        // 2.5, then component-specific adjustments ran, and only now do we patch the FG keys
        // required by this game. Never regenerate or mutate the shared profile from here.
        if (plan.Game.FrameGenerationSettings != null)
        {
            context.Journal.CaptureFile("OptiScaler.ini");
            InstallationComponentSettings.ApplyFrameGeneration(context.Ini, context.Backups,
                plan.Game, gameDir, plan.Gpu, plan.OptiscalerVersion);
        }

        // Apply the per-game quality ratio after the shared profile as another narrow INI patch.
        // GameControlled explicitly disables a ratio a profile may have enabled.
        if (plan.Game.UpscalingQualitySettings != null)
        {
            context.Journal.CaptureFile("OptiScaler.ini");
            InstallationComponentSettings.ApplyUpscalingQuality(context.Ini, context.Backups, plan.Game, gameDir);
        }

        // Apply the per-game output-upscaler backend after Quality, as another narrow INI patch.
        if (plan.Game.OutputUpscalerSettings != null)
        {
            context.Journal.CaptureFile("OptiScaler.ini");
            InstallationComponentSettings.ApplyOutputUpscaler(context.Ini, context.Backups, context.Layout, plan.Game, gameDir);
        }

        // "Mod + OptiScaler" needs no INI layer here: AmdNrBridgeService.EnsureAppliedAsync sets
        // what AMD-NR-bridge needs after this install, from each caller.
        return Task.CompletedTask;
    }
}

public sealed class CommitInstallStep : IComponentInstallStep
{
    public string Name => InstallationStepNames.Commit;

    public Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var plan = context.Plan;
        var gameDir = context.GameDir;
        var manifest = context.Manifest;

        manifest.ExpectedFinalMarkers = manifest.ExpectedFinalMarkers.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        manifest.OperationStatus = "committed";
        manifest.FinishedAtUtc = DateTime.UtcNow.ToString("O");
        context.Backups.SaveManifest(context.StoreKey, manifest);
        AppServices.Diagnostics.Log("[Install] Saved installation manifest to external store");

        // Immediately update the game object so the UI reflects the correct state without
        // waiting for the next full scan/analysis cycle.
        plan.Game.IsOptiscalerInstalled = true;
        if (!string.IsNullOrEmpty(plan.OptiscalerVersion))
            plan.Game.OptiscalerVersion = plan.OptiscalerVersion;

        AppServices.Diagnostics.Log("[Install] Re-analyzing game to update component information...");
        var analyzer = AppServices.Analyzer;
        GameAnalyzerService.InvalidateCacheForPath(plan.Game.InstallPath);
        analyzer.AnalyzeGame(plan.Game, forceRefresh: true);
        GameAnalyzerService.FlushCacheToDisk();

        AppServices.Diagnostics.Log($"[Install] OptiScaler installation completed successfully for {plan.Game.Name}");
        AppServices.Diagnostics.Log($"[Install] Total files installed: {manifest.InstalledFiles.Count}");
        AppServices.Diagnostics.Log($"[Install] Total files backed up: {manifest.BackedUpFiles.Count}");
        return Task.CompletedTask;
    }
}
