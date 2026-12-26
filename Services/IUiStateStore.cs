// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Models;

namespace OptiscalerClient.Services;

/// <summary>Persistence boundary for window geometry and live game-list filters.</summary>
public interface IUiStateStore
{
    string StateFilePath { get; }

    /// <summary>Returns <c>null</c> when no state file exists yet.</summary>
    UiState? Load();

    void Save(UiState state);
}
