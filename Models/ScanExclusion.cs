using System.Text.Json;
using System.Text.Json.Serialization;

namespace OptiscalerClient.Models;

/// <summary>
/// Represents a single entry in the scan exclusion list.
/// A game is excluded if its Name OR its install path ends with / contains PathSegment.
/// Both comparisons are case-insensitive.
/// </summary>
public class ScanExclusion
{
    /// <summary>
    /// Display-friendly name (e.g. "Wallpaper Engine").
    /// If non-empty, any game whose name matches this string is excluded.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The folder segment that appears after "…\steamapps\common\" (or any path component).
    /// Matching is done with a case-insensitive Contains check on the full install path,
    /// so partial folder names like "wallpaper_engine" or "Steamworks Shared" work correctly
    /// regardless of which Steam library the user has the game installed in.
    /// </summary>
    public string PathSegment { get; set; } = string.Empty;

    /// <summary>
    /// Optional regular-expression pattern tested against the full install path
    /// (case-insensitive). Useful for exclusions that require richer matching than
    /// a simple Contains check — e.g. matching a path component that may use either
    /// a space or a dash as separator ("Proton 8.0" vs "Proton-9.0").
    /// Evaluated in addition to PathSegment; either match is sufficient to exclude.
    /// </summary>
    public string? PathRegex { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

/// <summary>
/// The single canonical fallback exclusion list. Used by the config store whenever config.json
/// is missing or malformed; the shipped config.json template remains authoritative when present.
/// </summary>
public static class ScanExclusionDefaults
{
    public static List<ScanExclusion> CreateDefaultList() =>
    [
        new() { Name = "Wallpaper Engine",                   PathSegment = "wallpaper_engine"      },
        new() { Name = "Steamworks Common Redistributables", PathSegment = "Steamworks Shared"     },
        new() { Name = "Steam Linux Runtime",                PathSegment = "SteamLinuxRuntime"      },
        // All Proton variants: covers "Proton 8.0-5", "Proton Experimental", "Proton Hotfix",
        // "Proton EasyAntiCheat Runtime", "Proton BattlEye Runtime", and future names like
        // "Proton-9.0" that use a dash instead of a space.
        new() { Name = "Proton",                             PathRegex = @"[/\\]Proton[ \-]"      },
        new() { Name = "SteamVR",                            PathSegment = "SteamVR"               }
    ];
}
