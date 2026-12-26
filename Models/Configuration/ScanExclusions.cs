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
/// Controls how the scanner handles games that have no detectable upscaler DLLs.
/// </summary>
public enum UpscalerFilterMode
{
    /// <summary>Scan and show all games normally.</summary>
    ShowAll = 0,
    /// <summary>Scan all games, but automatically hide those without detectable upscalers.
    /// Hidden games remain in the list and can be un-hidden from Organize mode.</summary>
    HideWithoutUpscaler = 1,
    /// <summary>Do not add games that have no detectable DLSS / FSR / XeSS DLLs to the list.
    /// Warning: some games expose their upscaler DLLs outside the standard detection path
    /// and will not appear even if they do support upscaling.</summary>
    SkipWithoutUpscaler = 2,
}

/// <summary>
/// Configuration for scan sources.
/// </summary>
public sealed class ScanSourcesConfig
{
    public bool ScanSteam { get; set; } = true;
    public bool ScanHeroic { get; set; } = true;
    public bool ScanEpic { get; set; } = true;
    public bool ScanGOG { get; set; } = true;
    public bool ScanXbox { get; set; } = true;
    public bool ScanEA { get; set; } = true;
    public bool ScanUbisoft { get; set; } = true;
    public bool ScanLutris { get; set; } = true;
    public bool ScanItch { get; set; } = true;
    public List<string> CustomFolders { get; set; } = new();
    public UpscalerFilterMode UpscalerFilter { get; set; } = UpscalerFilterMode.ShowAll;

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

/// <summary>
/// Persisted scan exclusion list. Derives from <see cref="List{T}"/> so the legacy flat
/// <c>config.json</c> wire format stays a plain JSON array while callers get a named model.
/// </summary>
public sealed class ScanExclusions : List<ScanExclusion>
{
    public ScanExclusions()
    {
    }

    public ScanExclusions(IEnumerable<ScanExclusion> items) : base(items)
    {
    }
}

/// <summary>
/// Scanner sources, API keys and the persisted scan exclusion list.
/// </summary>
public sealed class ScanSettings
{
    public ScanSourcesConfig ScanSources { get; set; } = new();
    /// <summary>Persisted via <see cref="Services.ISecretStore"/>, never in config.json.</summary>
    [JsonIgnore]
    public string SteamGridDBApiKey { get; set; } = string.Empty;
    /// <summary>Persisted via <see cref="Services.ISecretStore"/>, never in config.json.</summary>
    [JsonIgnore]
    public string LastCoverSearchApiKey { get; set; } = string.Empty;
    public ScanExclusions ScanExclusions { get; set; } = new();
}
