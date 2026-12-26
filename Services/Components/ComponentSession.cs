// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services.Components;

/// <summary>
/// Per-facade configuration, local version ledger and status. The configuration itself comes
/// from the shared <see cref="IConfigStore"/>; this object only keeps the mutable session state
/// that used to live as private fields of ComponentManagementService.
/// </summary>
public sealed class ComponentSession
{
    public ComponentSession(ComponentServiceDependencies dependencies)
    {
        BaseDir = dependencies.AppDataRoot;
        CacheDir = dependencies.CacheDir;
        VersionFile = dependencies.VersionFile;
        ConfigFile = dependencies.ConfigFile;
        ReleasesCacheFile = dependencies.ReleasesCacheFile;
        RenodxCacheFile = dependencies.RenodxCacheFile;
        var runtimeState = dependencies.RuntimeState ?? AppServices.RuntimeState;
        State = runtimeState.Caches.GetOrCreate(ComponentState.CacheKey, () => new ComponentState());
        ConfigStore = dependencies.ConfigStore ?? new ConfigStore(
            ConfigFile,
            new UiStateStore(Path.Combine(BaseDir, "ui-state.json")),
            dependencies.Diagnostics,
            dependencies.ConfigPersistencePolicy ?? AppServices.ConfigPersistence,
            runtimeState);
        Diagnostics = dependencies.Diagnostics;
    }

    internal string BaseDir { get; }
    internal string CacheDir { get; }
    internal string VersionFile { get; }
    internal string ConfigFile { get; }
    internal string ReleasesCacheFile { get; }
    internal string RenodxCacheFile { get; }
    internal IConfigStore ConfigStore { get; }
    internal IDiagnosticSink Diagnostics { get; }
    internal ComponentState State { get; }

    internal AppConfiguration Config { get; set; } = new();
    internal ComponentVersions LocalVersions { get; set; } = new();
    internal ComponentVersions RemoteVersions { get; set; } = new();
    internal Exception? LastError { get; set; }
    internal bool IsOptiScalerUpdateAvailable { get; set; }
    internal bool IsFakenvapiUpdateAvailable { get; set; }
    internal bool IsNukemFGUpdateAvailable { get; set; }

    private Action? _statusChanged;
    internal event Action StatusChanged
    {
        add => _statusChanged += value;
        remove => _statusChanged -= value;
    }

    internal void RaiseStatusChanged() => _statusChanged?.Invoke();

    internal void LoadConfiguration()
    {
        try
        {
            Config = ConfigStore.Load();
        }
        catch (Exception ex)
        {
            Log($"[Config] Failed to load configuration, using defaults: {ex.Message}");
        }
    }

    internal void SaveConfiguration() => ConfigStore.Save(Config);

    internal void LoadLocalVersions()
    {
        if (!File.Exists(VersionFile)) return;
        try
        {
            LocalVersions = JsonSerializer.Deserialize(
                File.ReadAllText(VersionFile), OptimizerContext.Default.ComponentVersions) ?? new();
        }
        catch (Exception ex) { Log($"[Config] Corrupt versions file: {ex.Message}"); }
    }

    internal void SaveLocalVersions()
    {
        try
        {
            File.WriteAllText(VersionFile,
                JsonSerializer.Serialize(LocalVersions, OptimizerContext.Default.ComponentVersions));
        }
        catch (Exception ex) { Log($"[Config] Failed to save local versions: {ex.Message}"); }
    }

    internal void Log(string message) => Diagnostics.Log(message);
    internal void Log(Func<string> messageFactory) => Diagnostics.Log(messageFactory);
}
