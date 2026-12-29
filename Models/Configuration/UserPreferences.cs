// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Serialization;

namespace OptiscalerClient.Models;

/// <summary>
/// User preferences that are not tied to a window or a live game-list filter.
/// </summary>
public sealed class UserPreferences
{
    public string Language { get; set; } = "en";
    public bool Debug { get; set; } = false;
    public string DefaultProfileName { get; set; } = OptiScalerProfile.BuiltInDefaultName;
    public bool AnimationsEnabled { get; set; } = true;
    public bool PreferGridView { get; set; } = true;
    public string RenderingModePreference { get; set; } = "hardware";
    public bool ForcedSoftwareRenderingActive { get; set; } = false;
    public bool NotifiedAboutSoftwareRendering { get; set; } = false;
    public int UncleanShutdownStreak { get; set; } = 0;
    public bool RunInProgress { get; set; } = false;
    public int RenderFpsLimit { get; set; } = 60;

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}
