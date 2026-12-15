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
using System.Globalization;
using System.IO;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services.Installation;

/// <summary>
/// The narrow per-component INI patches (spoofing, frame generation, quality, output upscaler,
/// FSR4 fallback). Shared by the final INI layers of an install and by the facade methods that
/// apply the same settings later, so the two paths cannot drift apart.
/// </summary>
public static class InstallationComponentSettings
{
    public static void ApplySpoofing(IInstallationIniEditor ini, IGameLayoutResolver layout, Game game,
        string spoofingValue, string gameDir)
    {
        // OptiScaler auto-disables Dxgi spoofing once OptiPatcher patches a game, but NukemFG is
        // the documented exception on Windows. Windows-only: on Linux/Proton spoofing the DXGI
        // vendor as Nvidia while the real device is AMD/Intel breaks D3D12 device creation.
        var effectiveSpoofingValue = spoofingValue;
        if (OperatingSystem.IsWindows() &&
            string.Equals(spoofingValue, "auto", StringComparison.OrdinalIgnoreCase) &&
            game.FrameGenerationSettings is { Route: not FrameGenerationRoute.Disabled } fgSettings &&
            File.Exists(Path.Combine(layout.ResolveExtrasRootInstance(gameDir), "plugins", "OptiPatcher.asi")))
        {
            var fgConfigService = AppServices.FrameGeneration;
            var capabilities = fgConfigService.DetectCapabilities(game);
            var recommendation = fgConfigService.GetRecommendation(capabilities);
            var effectiveRoute = fgConfigService.ResolveEffectiveRoute(fgSettings, recommendation, capabilities);
            if (effectiveRoute == FrameGenerationRoute.Nukem)
                effectiveSpoofingValue = "true";
        }

        ini.Modify(gameDir, "Dxgi", effectiveSpoofingValue, "Spoofing");
        ini.Modify(gameDir, "StreamlineSpoofing", effectiveSpoofingValue, "Spoofing");
        ini.Modify(gameDir, "Vulkan", effectiveSpoofingValue, "Spoofing");
        ini.Modify(gameDir, "VulkanExtensionSpoofing", effectiveSpoofingValue, "Spoofing");
    }

    public static void ApplyFrameGeneration(IInstallationIniEditor ini, IBackupRestoreCoordinator backups,
        Game game, string gameDir, GpuInfo? gpu, string? optiscalerVersion)
    {
        if (game.FrameGenerationSettings == null)
            throw new InvalidOperationException("No per-game frame generation setting has been selected.");

        var service = AppServices.FrameGeneration;
        var capabilities = service.DetectCapabilities(game, gpu);
        var iniPatch = service.BuildIniSettings(game.FrameGenerationSettings, capabilities,
            optiscalerVersion ?? game.OptiscalerVersion);
        var patchedKeyCount = 0;
        foreach (var section in iniPatch)
        {
            foreach (var key in section.Value)
            {
                ini.Modify(gameDir, key.Key, key.Value, section.Key);
                patchedKeyCount++;
            }
        }

        game.FrameGenerationSettings.AppliedAtUtc = DateTime.UtcNow;
        var manifest = backups.LoadManifest(game.InstallPath);
        if (manifest != null)
        {
            manifest.FrameGenerationRouteApplied = game.FrameGenerationSettings.Route.ToString();
            manifest.FrameGenerationOutputApplied = game.FrameGenerationSettings.Output.ToString();
            manifest.MfgModeApplied = game.FrameGenerationSettings.MultiFrameMode.ToString();
            backups.SaveManifest(game.InstallPath, manifest);
        }
        AppServices.Diagnostics.Log($"[FrameGen] Applied {patchedKeyCount} INI override(s) after the selected profile: {game.FrameGenerationSettings.Route} -> {game.FrameGenerationSettings.Output} for {game.Name}; restart required.");
    }

    public static void ApplyUpscalingQuality(IInstallationIniEditor ini, IBackupRestoreCoordinator backups,
        Game game, string gameDir)
    {
        if (game.UpscalingQualitySettings == null)
            throw new InvalidOperationException("No per-game upscaling quality setting has been selected.");

        var settings = game.UpscalingQualitySettings;
        var isEnabled = settings.Preset != UpscalingQualityPreset.GameControlled;
        ini.Modify(gameDir, "UpscaleRatioOverrideEnabled", isEnabled ? "true" : "false", "UpscaleRatio");
        if (isEnabled)
        {
            var ratio = settings.Ratio.ToString("0.0#", CultureInfo.InvariantCulture);
            ini.Modify(gameDir, "UpscaleRatioOverrideValue", ratio, "UpscaleRatio");
        }
        else
        {
            ini.Modify(gameDir, "UpscaleRatioOverrideValue", "auto", "UpscaleRatio");
        }

        settings.AppliedAtUtc = DateTime.UtcNow;
        var manifest = backups.LoadManifest(game.InstallPath);
        if (manifest != null)
        {
            manifest.UpscalingQualityPresetApplied = settings.Preset.ToString();
            manifest.UpscalingQualityRatioApplied = isEnabled ? settings.Ratio : null;
            backups.SaveManifest(game.InstallPath, manifest);
        }

        AppServices.Diagnostics.Log(isEnabled
            ? $"[Quality] Applied {settings.Preset} ({settings.Ratio:0.00}x) after the selected profile for {game.Name}; restart required."
            : $"[Quality] Disabled the quality ratio override for {game.Name}; the game controls input resolution.");
    }

    public static void ApplyOutputUpscaler(IInstallationIniEditor ini, IBackupRestoreCoordinator backups,
        IGameLayoutResolver layout, Game game, string gameDir)
    {
        if (game.OutputUpscalerSettings == null)
            throw new InvalidOperationException("No per-game output upscaler setting has been selected.");

        var settings = game.OutputUpscalerSettings;
        (string dx11, string dx12, string vulkan, string upscalerIndex) values = settings.Backend switch
        {
            OutputUpscalerBackend.Fsr2 => ("fsr22", "fsr22", "fsr22", "auto"),
            // Fsr3 forces UpscalerIndex=1 so it never auto-upgrades to FSR4 on RDNA4; Fsr4
            // leaves it on auto so OptiScaler can fall back to FSR3 on unsupported hardware.
            OutputUpscalerBackend.Fsr3 => ("fsr31_12", "fsr31", "fsr31_12", "1"),
            OutputUpscalerBackend.Fsr4 => ("fsr31_12", "fsr31", "fsr31_12", "auto"),
            OutputUpscalerBackend.XeSS => ("xess", "xess", "xess", "auto"),
            OutputUpscalerBackend.Dlss => ("dlss", "dlss", "dlss", "auto"),
            _ => ResolveUpscalersFromAppliedProfile(backups, game, gameDir, layout)
        };

        ini.Modify(gameDir, "Dx11Upscaler", values.dx11, "Upscalers");
        ini.Modify(gameDir, "Dx12Upscaler", values.dx12, "Upscalers");
        ini.Modify(gameDir, "VulkanUpscaler", values.vulkan, "Upscalers");
        ini.Modify(gameDir, "UpscalerIndex", values.upscalerIndex, "FSR");

        settings.AppliedAtUtc = DateTime.UtcNow;
        var manifest = backups.LoadManifest(game.InstallPath);
        if (manifest != null)
        {
            manifest.OutputUpscalerBackendApplied = settings.Backend.ToString();
            backups.SaveManifest(game.InstallPath, manifest);
        }

        AppServices.Diagnostics.Log($"[OutputUpscaler] Applied {settings.Backend} after the selected profile for {game.Name}; restart required.");
    }

    /// <summary>Default re-resolves the Upscalers keys from the profile currently applied to this
    /// game (recorded on the manifest) by generating that profile's INI in memory and reading it.</summary>
    private static (string dx11, string dx12, string vulkan, string upscalerIndex) ResolveUpscalersFromAppliedProfile(
        IBackupRestoreCoordinator backups, Game game, string gameDir, IGameLayoutResolver layout)
    {
        var profileService = AppServices.Profiles;
        var manifest = backups.LoadManifest(game.InstallPath);
        var profile = (!string.IsNullOrWhiteSpace(manifest?.AppliedProfileName)
            ? profileService.GetProfileByName(manifest!.AppliedProfileName!)
            : null) ?? OptiScalerProfile.CreateDefault();

        var existingIniPath = layout.ResolveOptiScalerIniPathInstance(gameDir);
        var generated = profileService.GenerateOptiScalerIni(profile, existingIniPath);
        return (
            InstallationIniEditor.ExtractIniValue(generated, "Upscalers", "Dx11Upscaler") ?? "fsr22",
            InstallationIniEditor.ExtractIniValue(generated, "Upscalers", "Dx12Upscaler") ?? "xess",
            InstallationIniEditor.ExtractIniValue(generated, "Upscalers", "VulkanUpscaler") ?? "fsr22",
            InstallationIniEditor.ExtractIniValue(generated, "FSR", "UpscalerIndex") ?? "auto"
        );
    }

    /// <summary>Forces the FSR 4 software fallback keys on GPUs without native FP8 support.
    /// RDNA4 gets FSR4 by default; every other GPU needs Fsr4ForceModel=2 and UpscalerIndex=0.</summary>
    public static void ConfigureFsr4IntFallback(IInstallationIniEditor ini, IGameLayoutResolver layout,
        string gameDir, bool isRdna4, bool isRdna2)
    {
        if (isRdna4) return;

        ini.Modify(gameDir, "UpscalerIndex", "0", "FSR");
        ini.Modify(gameDir, "Fsr4ForceModel", "2", "FSR");
        ini.Modify(gameDir, "Fsr4ForceEnableInt8", "true", "FSR");
        ini.Modify(gameDir, "Fsr4Update", "true", "FSR");

        if (isRdna2 && File.Exists(Path.Combine(layout.ResolveExtrasRootInstance(gameDir), Fsr4Int8DllHelper.CustomRdna2FileName)))
            ini.Modify(gameDir, "LoadCustomAmdxc64OnRdna2", "true", "Plugins");
    }
}
