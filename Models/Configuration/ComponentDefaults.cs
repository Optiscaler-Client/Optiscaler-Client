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
