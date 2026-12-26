// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Serialization;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services;

/// <summary>
/// Stores UI state beside config.json. The file is an additional, newer source of truth; the
/// same values continue to be mirrored into config.json so older clients keep working.
/// </summary>
public sealed class UiStateStore : IUiStateStore
{
    public UiStateStore(string stateFilePath)
    {
        StateFilePath = stateFilePath;
    }

    public string StateFilePath { get; }

    public UiState? Load()
    {
        if (!File.Exists(StateFilePath)) return null;
        try
        {
            return JsonSerializer.Deserialize(File.ReadAllText(StateFilePath), UiStateJsonContext.Default.UiState);
        }
        catch (Exception ex)
        {
            AppLogger.Shared.Warn($"[UiStateStore] Failed to load {StateFilePath}: {ex.Message}");
            return null;
        }
    }

    public void Save(UiState state)
    {
        try
        {
            var parent = Path.GetDirectoryName(StateFilePath);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            File.WriteAllText(StateFilePath,
                JsonSerializer.Serialize(state, UiStateJsonContext.Default.UiState));
        }
        catch (Exception ex)
        {
            AppLogger.Shared.Warn($"[UiStateStore] Failed to save {StateFilePath}: {ex.Message}");
        }
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)]
[JsonSerializable(typeof(UiState))]
internal partial class UiStateJsonContext : JsonSerializerContext
{
}
