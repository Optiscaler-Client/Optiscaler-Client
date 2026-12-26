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
using System.IO;
using System.Text.Json;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services;

/// <summary>
/// The one place that reads/writes config.json. It preserves the original priority order:
/// AppData first, then the shipped install-dir template for repository endpoints and exclusions,
/// then built-in defaults. A single process-wide instance is shared per config path so callers
/// (component service, exclusion service, startup migration) observe the same object.
/// </summary>
public sealed class ConfigStore : IConfigStore
{
    private readonly IDiagnosticSink _diagnostics = AppServices.Diagnostics;

    /// <summary>
    /// Process-wide kill switch set when the user clears app settings: the app closes right
    /// after, and exit-time saves (window state, RenderingSafetyNet.MarkCleanShutdown) must not
    /// recreate the config/ui-state files that were just deleted.
    /// </summary>
    public static bool PersistenceSuppressed { get; set; }

    private static readonly object Sync = new();
    private static readonly Dictionary<string, AppConfiguration> Shared = new(StringComparer.OrdinalIgnoreCase);

    private readonly IUiStateStore _uiStateStore;

    public ConfigStore()
        : this(Path.Combine(AppPaths.GetAppDataRoot(), "config.json"))
    {
    }

    public ConfigStore(string configFilePath)
        : this(configFilePath, new UiStateStore(
            Path.Combine(Path.GetDirectoryName(Path.GetFullPath(configFilePath)) ?? ".", "ui-state.json")))
    {
    }

    public ConfigStore(string configFilePath, IUiStateStore uiStateStore, IDiagnosticSink? diagnostics = null)
    {
        ConfigFilePath = Path.GetFullPath(configFilePath);
        _uiStateStore = uiStateStore;
        _diagnostics = diagnostics ?? AppServices.Diagnostics;
    }

    public string ConfigFilePath { get; }

    public AppConfiguration Load()
    {
        lock (Sync)
        {
            if (Shared.TryGetValue(ConfigFilePath, out var cached)) return cached;

            AppConfiguration config;
            try
            {
                if (File.Exists(ConfigFilePath))
                {
                    var json = File.ReadAllText(ConfigFilePath);
                    config = JsonSerializer.Deserialize(json, OptimizerContext.Default.AppConfiguration) ?? new();
                    System.Diagnostics.Debug.WriteLine($"[Config] Loaded from AppData: {ConfigFilePath}");

                    // Repo endpoints belong to the installed client, not to a user snapshot:
                    // overlay the shipped template on every start, in memory only.
                    MergeFromTemplate(config);
                }
                else
                {
                    config = new AppConfiguration();
                    MergeFromTemplate(config);

                    // First run only: normalize and persist the seeded config to AppData atomically.
                    try
                    {
                        var directory = Path.GetDirectoryName(ConfigFilePath) ?? ".";
                        Directory.CreateDirectory(directory);
                        var initialTemp = Path.Combine(directory,
                            $".{Path.GetFileName(ConfigFilePath)}.{Guid.NewGuid():N}.tmp");
                        try
                        {
                            File.WriteAllText(initialTemp,
                                JsonSerializer.Serialize(config, OptimizerContext.Default.AppConfiguration));
                            RestrictToCurrentUser(initialTemp);
                            File.Move(initialTemp, ConfigFilePath, overwrite: true);
                        }
                        finally
                        {
                            try { if (File.Exists(initialTemp)) File.Delete(initialTemp); } catch { /* best effort */ }
                        }
                    }
                    catch (Exception ex)
                    {
                        _diagnostics.Log($"[Config] Failed to persist initial config: {ex.Message}");
                    }
                }

                // ui-state.json is newer than the legacy config keys: when present it wins.
                var uiState = _uiStateStore.Load();
                if (uiState != null) config.UiState = uiState;

                Shared[ConfigFilePath] = config;
            }
            catch (Exception ex)
            {
                _diagnostics.Log($"[Config] Failed to load configuration, using defaults: {ex.Message}");
                try
                {
                    if (File.Exists(ConfigFilePath))
                    {
                        var corruptPath = $"{ConfigFilePath}.corrupt-{DateTime.UtcNow:yyyyMMddHHmmss}";
                        File.Copy(ConfigFilePath, corruptPath, overwrite: true);
                    }
                }
                catch (Exception backupEx)
                {
                    _diagnostics.Log($"[Config] Could not back up corrupt configuration: {backupEx.Message}");
                }
                config = new AppConfiguration();
                Shared[ConfigFilePath] = config;
            }

            return config;
        }
    }

    public void Save(AppConfiguration config)
    {
        if (PersistenceSuppressed) return;
        try
        {
            lock (Sync)
            {
                var json = JsonSerializer.Serialize(config, OptimizerContext.Default.AppConfiguration);
                var directory = Path.GetDirectoryName(ConfigFilePath) ?? ".";
                Directory.CreateDirectory(directory);
                var tempPath = Path.Combine(
                    directory, $".{Path.GetFileName(ConfigFilePath)}.{Guid.NewGuid():N}.tmp");
                try
                {
                    File.WriteAllText(tempPath, json);
                    RestrictToCurrentUser(tempPath);
                    File.Move(tempPath, ConfigFilePath, overwrite: true);
                }
                finally
                {
                    try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* best effort */ }
                }
                _uiStateStore.Save(config.UiState);
                Shared[ConfigFilePath] = config;
                System.Diagnostics.Debug.WriteLine($"[Config] Saved to: {ConfigFilePath}");
                System.Diagnostics.Debug.WriteLine($"[Config] WindowMaximized: {config.WindowMaximized}, PreferGridView: {config.PreferGridView}");
            }
        }
        catch (Exception ex)
        {
            _diagnostics.Log($"[Config] Save error: {ex.Message}");
            System.Diagnostics.Debug.WriteLine($"[Config] Save error: {ex.Message}");
        }
    }

    /// <summary>Config may contain a proxy password or API key; keep it owner-only on Unix.</summary>
    private static void RestrictToCurrentUser(string path)
    {
        if (OperatingSystem.IsWindows()) return;
        try
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Config] Could not restrict config permissions: {ex.Message}");
        }
    }

    public IReadOnlyList<ScanExclusion> LoadExclusions()
    {
        try
        {
            if (!File.Exists(ConfigFilePath)) return ScanExclusionDefaults.CreateDefaultList();

            using var doc = JsonDocument.Parse(File.ReadAllText(ConfigFilePath));
            if (!doc.RootElement.TryGetProperty("ScanExclusions", out var arr) ||
                arr.ValueKind != JsonValueKind.Array)
                return ScanExclusionDefaults.CreateDefaultList();

            var list = new List<ScanExclusion>();
            foreach (var item in arr.EnumerateArray())
            {
                list.Add(new ScanExclusion
                {
                    Name = item.TryGetProperty("Name", out var n) ? n.GetString() ?? "" : "",
                    PathSegment = item.TryGetProperty("PathSegment", out var p) ? p.GetString() ?? "" : "",
                    PathRegex = item.TryGetProperty("PathRegex", out var r) ? r.GetString() ?? "" : ""
                });
            }
            return list;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Config] Failed to load exclusions: {ex.Message}");
            return ScanExclusionDefaults.CreateDefaultList();
        }
    }

    /// <summary>
    /// Reads the install-dir config.json (if present) and copies non-empty repository values and
    /// the initial exclusion list into <paramref name="target"/>. User preferences are untouched.
    /// </summary>
    private static void MergeFromTemplate(AppConfiguration target)
    {
        try
        {
            // Read the repository template from the assembly's embedded resource, never from a
            // file beside the executable or in the working directory: a writable install folder
            // could otherwise redirect every download to attacker-controlled repositories.
            string? json;
            using (var resource = typeof(ConfigStore).Assembly.GetManifestResourceStream("config.json"))
            {
                if (resource == null) return;
                using var reader = new StreamReader(resource);
                json = reader.ReadToEnd();
            }
            var template = JsonSerializer.Deserialize(json, OptimizerContext.Default.AppConfiguration);
            if (template == null) return;

            var source = template.Repositories;
            var dest = target.Repositories;
            if (!string.IsNullOrEmpty(source.App.RepoOwner)) dest.App = source.App;
            if (!string.IsNullOrEmpty(source.OptiScaler.RepoOwner)) dest.OptiScaler = source.OptiScaler;
            if (!string.IsNullOrEmpty(source.OptiScalerBetas.RepoOwner)) dest.OptiScalerBetas = source.OptiScalerBetas;
            if (!string.IsNullOrEmpty(source.OptiScalerNightly.RepoOwner)) dest.OptiScalerNightly = source.OptiScalerNightly;
            if (!string.IsNullOrEmpty(source.Streamline.RepoOwner)) dest.Streamline = source.Streamline;
            if (!string.IsNullOrEmpty(source.OptiScalerExtras.RepoOwner)) dest.OptiScalerExtras = source.OptiScalerExtras;
            if (!string.IsNullOrEmpty(source.OptiScalerExtrasFp8.RepoOwner)) dest.OptiScalerExtrasFp8 = source.OptiScalerExtrasFp8;
            if (!string.IsNullOrEmpty(source.Fakenvapi.RepoOwner)) dest.Fakenvapi = source.Fakenvapi;
            if (!string.IsNullOrEmpty(source.NukemFG.RepoOwner)) dest.NukemFG = source.NukemFG;
            if (!string.IsNullOrEmpty(source.OptiPatcher.RepoOwner)) dest.OptiPatcher = source.OptiPatcher;
            if (!string.IsNullOrEmpty(source.XeFGUnlock.RepoOwner)) dest.XeFGUnlock = source.XeFGUnlock;
            if (!string.IsNullOrEmpty(source.DlssEnablerMirror.RepoOwner)) dest.DlssEnablerMirror = source.DlssEnablerMirror;
            if (!string.IsNullOrEmpty(source.HelixSR.RepoOwner)) dest.HelixSR = source.HelixSR;

            if (target.ScanExclusions.Count == 0 && template.ScanExclusions.Count > 0)
                target.ScanExclusions = template.ScanExclusions;
        }
        catch (Exception ex)
        {
            AppServices.Diagnostics.Log($"[Config] Failed to merge repos from template: {ex.Message}");
        }
    }
}
