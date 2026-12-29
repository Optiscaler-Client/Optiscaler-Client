// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Models;

/// <summary>One OptiScaler.ini value set by AmdNrBridgeService.ApplyAsync. Original is the value
/// before (null when the key was absent) — what AmdNrBridgeService.Remove puts back. Persisted on
/// Game.AmdNrBridgeIniChanges so an uninstall after an app restart can still restore them.</summary>
public class AmdNrBridgeIniChange
{
    public string Section { get; set; } = "";
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public string? Original { get; set; }

    public AmdNrBridgeIniChange() { }

    public AmdNrBridgeIniChange(string section, string key, string value, string? original)
    {
        Section = section;
        Key = key;
        Value = value;
        Original = original;
    }
}
