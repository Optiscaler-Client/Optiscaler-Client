// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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
