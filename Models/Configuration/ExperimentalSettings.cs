// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Serialization;

namespace OptiscalerClient.Models;

/// <summary>
/// Opt-in switches for experimental features. Kept separate from general preferences so the
/// visibility gate has one home and can be audited independently.
/// </summary>
public sealed class ExperimentalSettings
{
    public bool ShowExperimentalFeatures { get; set; } = false;

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}
