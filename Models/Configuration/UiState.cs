// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Serialization;

namespace OptiscalerClient.Models
{
    /// <summary>
    /// Transient UI/session state: window geometry, game-list filters and scan-drive roots.
    /// It is persisted by <see cref="Services.IUiStateStore"/> and mirrored into the legacy
    /// AppConfiguration JSON keys so older clients still read it. <see cref="UiStateStore"/>
    /// remains the newer source of truth when <c>ui-state.json</c> exists.
    /// </summary>
    public sealed class UiState
    {
        public double WindowWidth { get; set; } = 1200;
        public double WindowHeight { get; set; } = 720;
        public bool WindowMaximized { get; set; } = false;
        public double WindowLeft { get; set; } = double.NaN;
        public double WindowTop { get; set; } = double.NaN;

        public bool HideGamesWithoutUpscaler { get; set; } = false;
        public bool ShowOnlyInstalled { get; set; } = false;
        public bool ShowOnlyFavorites { get; set; } = false;
        public LibraryFilters AdvancedFilters { get; set; } = new();
        public LibrarySortMode SortMode { get; set; } = LibrarySortMode.Custom;
        public string? DefaultGpuId { get; set; } = null;
        public bool HasShownInitialScanPrompt { get; set; } = false;
        public bool HasCompletedInitialScan { get; set; } = false;
        public List<string> ScanDriveRoots { get; set; } = new();

        /// <summary>Unknown fields written by newer builds survive load/save of ui-state.json.</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? ExtensionData { get; set; }
    }
}
