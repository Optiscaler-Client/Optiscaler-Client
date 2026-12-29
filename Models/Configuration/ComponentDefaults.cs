// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Models;

/// <summary>
/// Pre-selected versions/options for component installs and version pickers.
/// </summary>
public sealed class ComponentDefaults
{
    public string? DefaultExtrasVersion { get; set; } = null;
    public Fsr4DllVariant? DefaultExtrasVariant { get; set; } = null;
    public string? DefaultOptiScalerVersion { get; set; } = null;
    public bool AutoLatestOptiScalerDefault { get; set; } = true;
    public string DefaultOptiScalerChannel { get; set; } = "stable";
    public string? DefaultOptiPatcherVersion { get; set; } = null;
    public string? DefaultFakenvapiVersion { get; set; } = null;
    public string? DefaultHelixSRVersion { get; set; } = null;
    public string? DefaultNukemFGVersion { get; set; } = null;
    public string? DefaultRenodxVersion { get; set; } = null;
    public string? DefaultInjectionMethod { get; set; } = null;
    public string? DefaultDxgiSpoofing { get; set; } = null;
    public string DefaultDlssNrOnAmdMode { get; set; } = "none";
    public string? DefaultDlssNrOnAmdDanielVersion { get; set; } = null;
    public string? DefaultDlssNrOnAmdWrapperVersion { get; set; } = null;
    public string? DefaultAmdNrBridgeVersion { get; set; } = null;
    public UpscalingQualityPreset? DefaultUpscalingQualityPreset { get; set; } = null;
    public double? DefaultUpscalingCustomRatio { get; set; } = null;
    public OutputUpscalerBackend? DefaultOutputUpscalerBackend { get; set; } = null;
    public GameFrameGenerationSettings? DefaultFrameGenerationSettings { get; set; } = null;
    public bool Fsr4SwapAskEveryTime { get; set; } = true;
    public List<string> Fsr4SwapDefaultFileKeys { get; set; } = new();
    public List<string> CustomOptiScalerVersions { get; set; } = new();
    public List<string> CustomExtrasVersions { get; set; } = new();
    public Dictionary<string, Fsr4DllVariant> CustomExtrasVariants { get; set; } = new();
}
