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
        public string? DefaultGpuId { get; set; } = null;
        public bool HasShownInitialScanPrompt { get; set; } = false;
        public bool HasCompletedInitialScan { get; set; } = false;
        public List<string> ScanDriveRoots { get; set; } = new();

        /// <summary>Unknown fields written by newer builds survive load/save of ui-state.json.</summary>
        [JsonExtensionData]
        public Dictionary<string, JsonElement>? ExtensionData { get; set; }
    }
}
