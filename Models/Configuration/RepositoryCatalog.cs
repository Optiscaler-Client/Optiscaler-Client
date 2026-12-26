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
/// Configuration for a GitHub repository endpoint.
/// </summary>
public class RepositoryConfig
{
    public string RepoOwner { get; set; } = string.Empty;
    public string RepoName { get; set; } = string.Empty;

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

/// <summary>
/// GitHub repository endpoints owned by the installed client. Overlaid from the shipped
/// config.json template on every start; never rewritten from user preferences.
/// </summary>
public sealed class RepositoryCatalog
{
    public RepositoryConfig App { get; set; } = new();
    public RepositoryConfig OptiScaler { get; set; } = new();
    public RepositoryConfig OptiScalerBetas { get; set; } = new();
    public RepositoryConfig OptiScalerNightly { get; set; } = new();
    public RepositoryConfig Streamline { get; set; } = new();
    public RepositoryConfig OptiScalerExtras { get; set; } = new();
    public RepositoryConfig OptiScalerExtrasFp8 { get; set; } = new();
    public RepositoryConfig Fakenvapi { get; set; } = new();
    public RepositoryConfig HelixSR { get; set; } = new();
    public RepositoryConfig NukemFG { get; set; } = new();
    public RepositoryConfig OptiPatcher { get; set; } = new();
    public RepositoryConfig XeFGUnlock { get; set; } = new();
    public RepositoryConfig DlssEnablerMirror { get; set; } = new();

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}
