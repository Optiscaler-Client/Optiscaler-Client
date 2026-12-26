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
