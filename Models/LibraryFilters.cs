// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Models;

/// <summary>Persisted as raw integers in ui-state.json, append only.</summary>
public enum LibraryTechnology
{
    Dlss = 0,
    Fsr = 1,
    Xess = 2,
    FrameGeneration = 3
}

/// <summary>Order of the game list. Persisted as raw integers in ui-state.json, append only.</summary>
public enum LibrarySortMode
{
    /// <summary>The library's own order, which the user arranges in organize mode.</summary>
    Custom = 0,
    NameAscending = 1,
    NameDescending = 2,
    Platform = 3
}

/// <summary>Selector filters of the game list. A null value means "show all".</summary>
public sealed class LibraryFilters
{
    public GamePlatform? Platform { get; set; }
    public LibraryTechnology? Technology { get; set; }
    public CompatibilityStatus? Compatibility { get; set; }
    public string? InstalledVersion { get; set; }
}
