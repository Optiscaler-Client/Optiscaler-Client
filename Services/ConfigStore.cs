// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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
    private readonly IDiagnosticSink _diagnostics;
    private readonly IUiStateStore _uiStateStore;
    private readonly IConfigPersistencePolicy _persistencePolicy;
    private readonly IRuntimeState _runtimeState;
    private readonly ISecretStore _secretStore;

    /// <summary>
    /// Cache of loaded config objects for this runtime state, keyed by config path. Formerly a
    /// process-wide static dictionary; scoping it through <see cref="IRuntimeState"/> lets tests
    /// isolate state while production keeps the same per-path sharing through AppServices.
    /// </summary>
    private sealed class ConfigCache
    {
        internal readonly object Sync = new();
        internal readonly Dictionary<string, AppConfiguration> Shared = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Last secret values read from or written to the store, so that saves triggered by
        /// unrelated settings (e.g. every window move) do not touch the OS keyring.</summary>
        internal readonly Dictionary<(string Path, string Key), string> SyncedSecrets = new();
    }

    public ConfigStore()
        : this(Path.Combine(AppServices.RuntimeState.AppDataRoot.RootPath, "config.json"))
    {
    }

    public ConfigStore(string configFilePath)
        : this(configFilePath, new UiStateStore(
            Path.Combine(Path.GetDirectoryName(Path.GetFullPath(configFilePath)) ?? ".", "ui-state.json")))
    {
    }

    public ConfigStore(
        string configFilePath,
        IUiStateStore uiStateStore,
        IDiagnosticSink? diagnostics = null,
        IConfigPersistencePolicy? persistencePolicy = null,
        IRuntimeState? runtimeState = null,
        ISecretStore? secretStore = null)
    {
        ConfigFilePath = Path.GetFullPath(configFilePath);
        _uiStateStore = uiStateStore;
        _runtimeState = runtimeState ?? AppServices.RuntimeState;
        _diagnostics = diagnostics ?? AppServices.Diagnostics;
        _persistencePolicy = persistencePolicy ?? AppServices.ConfigPersistence;
        _secretStore = secretStore ?? SecretStoreFactory.CreateForConfigDirectory(
            Path.GetDirectoryName(ConfigFilePath) ?? ".");
    }

    private ConfigCache Cache => _runtimeState.Caches.GetOrCreate("config-store", () => new ConfigCache());

    public string ConfigFilePath { get; }

    /// <summary>The secret store backing proxy/API credentials for this config file.</summary>
    public ISecretStore SecretStore => _secretStore;

    public AppConfiguration Load()
    {
        var cache = Cache;
        lock (cache.Sync)
        {
            if (cache.Shared.TryGetValue(ConfigFilePath, out var cached)) return cached;

            AppConfiguration config;
            try
            {
                if (File.Exists(ConfigFilePath))
                {
                    var json = File.ReadAllText(ConfigFilePath);

                    // Bring old/versioned configs (and composed-section JSON) into the current flat
                    // schema before deserialization; unknown fields are preserved in the JSON tree.
                    var rawJson = ConfigMigrator.MigrateJsonString(json, out var schemaChanged);
                    config = JsonSerializer.Deserialize(rawJson, OptimizerContext.Default.AppConfiguration) ?? new();
                    _diagnostics.Debug($"Loaded from AppData: {ConfigFilePath}", "Config");

                    // Repo endpoints belong to the installed client, not to a user snapshot:
                    // overlay the shipped template on every start, in memory only.
                    MergeFromTemplate(config);

                    // Legacy config.json files stored proxy/API secrets as plaintext. Move them
                    // into ISecretStore and rewrite only the fields needed to remove them, so
                    // unknown/future JSON properties survive the migration untouched.
                    var legacySecrets = ExtractLegacySecrets(rawJson, out var strippedJson);
                    var legacySecretsStored = ApplySecretsFromStore(config, legacySecrets);
                    // Never strip plaintext from config.json unless every legacy secret was
                    // safely stored: a keyring failure must not destroy the only copy.
                    var migratedJson = !legacySecretsStored
                        ? (schemaChanged ? rawJson : null)
                        : strippedJson ?? (schemaChanged ? rawJson : null);
                    if (migratedJson != null)
                    {
                        try
                        {
                            WriteConfigFileAtomic(migratedJson);
                            _diagnostics.Debug(
                                strippedJson != null
                                    ? "[Config] Migrated legacy secrets out of config.json."
                                    : "[Config] Migrated config.json to the current schema version.",
                                "Config");
                        }
                        catch (Exception ex)
                        {
                            _diagnostics.Warn(
                                $"[Config] Failed to rewrite config after migration: {ex.Message}",
                                "Config");
                        }
                    }
                }
                else
                {
                    config = new AppConfiguration();
                    MergeFromTemplate(config);
                    ApplySecretsFromStore(config, legacySecrets: null);

                    // First run only: normalize and persist the seeded config to AppData atomically.
                    try
                    {
                        WriteConfigFileAtomic(
                            JsonSerializer.Serialize(config, OptimizerContext.Default.AppConfiguration));
                    }
                    catch (Exception ex)
                    {
                        _diagnostics.Log($"[Config] Failed to persist initial config: {ex.Message}");
                    }
                }

                // ui-state.json is newer than the legacy config keys: when present it wins.
                var uiState = _uiStateStore.Load();
                if (uiState != null) config.UiState = uiState;

                cache.Shared[ConfigFilePath] = config;
            }
            catch (Exception ex)
            {
                _diagnostics.Log($"[Config] Failed to load configuration, using defaults: {ex.Message}");
                try
                {
                    if (File.Exists(ConfigFilePath))
                    {
                        var corruptPath = $"{ConfigFilePath}.corrupt-{_runtimeState.Clock.UtcNow:yyyyMMddHHmmss}";
                        File.Copy(ConfigFilePath, corruptPath, overwrite: true);
                    }
                }
                catch (Exception backupEx)
                {
                    _diagnostics.Log($"[Config] Could not back up corrupt configuration: {backupEx.Message}");
                }
                config = new AppConfiguration();
                cache.Shared[ConfigFilePath] = config;
            }

            return config;
        }
    }

    public void Save(AppConfiguration config)
    {
        if (_persistencePolicy.IsPersistenceSuppressed) return;
        try
        {
            var cache = Cache;
            lock (cache.Sync)
            {
                PersistSecrets(config);
                if (config.ConfigSchemaVersion < AppConfiguration.CurrentSchemaVersion)
                    config.ConfigSchemaVersion = AppConfiguration.CurrentSchemaVersion;
                var json = JsonSerializer.Serialize(config, OptimizerContext.Default.AppConfiguration);
                WriteConfigFileAtomic(json);
                _uiStateStore.Save(config.UiState);
                cache.Shared[ConfigFilePath] = config;
                _diagnostics.Debug($"Saved to: {ConfigFilePath}", "Config");
                _diagnostics.Debug($"WindowMaximized: {config.WindowMaximized}, PreferGridView: {config.PreferGridView}", "Config");
            }
        }
        catch (Exception ex)
        {
            _diagnostics.Warn($"Save error: {ex.Message}", "Config");
        }
    }

    private static Dictionary<string, string?> ExtractLegacySecrets(
        string rawJson, out string? strippedJson)
    {
        strippedJson = null;
        var secrets = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (JsonNode.Parse(rawJson) is not JsonObject root) return secrets;

        var changed = false;
        if (TakeStringProperty(root, "SteamGridDBApiKey", out var steamKey))
        {
            secrets[SecretKeys.SteamGridDBApiKey] = steamKey;
            changed = true;
        }
        if (TakeStringProperty(root, "LastCoverSearchApiKey", out var lastKey))
        {
            secrets[SecretKeys.LastCoverSearchApiKey] = lastKey;
            changed = true;
        }
        if (root.TryGetPropertyValue("Network", out var networkNode) &&
            networkNode is JsonObject network &&
            TakeStringProperty(network, "ProxyPassword", out var proxyPassword))
        {
            secrets[SecretKeys.ProxyPassword] = proxyPassword;
            changed = true;
        }

        if (changed)
            strippedJson = JsonTree.WriteIndented(root);
        return secrets;
    }

    private static bool TakeStringProperty(JsonObject obj, string propertyName, out string? value)
    {
        value = null;
        if (!obj.TryGetPropertyValue(propertyName, out var node)) return false;
        obj.Remove(propertyName);
        if (node is JsonValue jsonValue && jsonValue.TryGetValue<string>(out var text))
            value = text;
        return true;
    }

    private bool ApplySecretsFromStore(
        AppConfiguration config, IReadOnlyDictionary<string, string?>? legacySecrets)
    {
        var allStored = true;
        allStored &= ApplySecret(SecretKeys.ProxyPassword, legacySecrets,
            value => config.Network.ProxyPassword = string.IsNullOrEmpty(value) ? null : value);
        allStored &= ApplySecret(SecretKeys.SteamGridDBApiKey, legacySecrets,
            value => config.Scanning.SteamGridDBApiKey = value ?? string.Empty);
        allStored &= ApplySecret(SecretKeys.LastCoverSearchApiKey, legacySecrets,
            value => config.Scanning.LastCoverSearchApiKey = value ?? string.Empty);
        return allStored;
    }

    private bool ApplySecret(
        string key,
        IReadOnlyDictionary<string, string?>? legacySecrets,
        Action<string?> apply)
    {
        if (legacySecrets != null && legacySecrets.TryGetValue(key, out var legacyValue))
        {
            if (!string.IsNullOrEmpty(legacyValue))
            {
                try
                {
                    _secretStore.Set(key, legacyValue);
                }
                catch (Exception ex)
                {
                    _diagnostics.Warn(
                        $"[Config] Failed to store migrated secret '{key}': {ex.Message}", "Config");
                    apply(legacyValue);
                    return false;
                }
                MarkSecretSynced(key, legacyValue);
                apply(legacyValue);
                return true;
            }
            // A legacy empty field still gets stripped; fall through to any existing stored value.
        }

        string? stored = null;
        try
        {
            stored = _secretStore.Get(key);
        }
        catch (Exception ex)
        {
            _diagnostics.Warn($"[Config] Failed to read secret '{key}': {ex.Message}", "Config");
        }
        // Also after a failed read: an unreadable secret must not be deleted by the next save.
        MarkSecretSynced(key, stored);
        apply(stored);
        return true;
    }

    private void MarkSecretSynced(string key, string? value) =>
        Cache.SyncedSecrets[(ConfigFilePath, key)] = value ?? string.Empty;

    private void PersistSecrets(AppConfiguration config)
    {
        PersistSecret(SecretKeys.ProxyPassword, config.Network.ProxyPassword);
        PersistSecret(SecretKeys.SteamGridDBApiKey, config.Scanning.SteamGridDBApiKey);
        PersistSecret(SecretKeys.LastCoverSearchApiKey, config.Scanning.LastCoverSearchApiKey);
    }

    private void PersistSecret(string key, string? value)
    {
        if (Cache.SyncedSecrets.TryGetValue((ConfigFilePath, key), out var synced) &&
            string.Equals(synced, value ?? string.Empty, StringComparison.Ordinal))
            return;

        if (!string.IsNullOrEmpty(value))
        {
            try
            {
                _secretStore.Set(key, value);
                MarkSecretSynced(key, value);
            }
            catch (Exception ex)
            {
                _diagnostics.Warn($"[Config] Failed to persist secret '{key}': {ex.Message}", "Config");
            }
            return;
        }

        // Clearing a secret must not silently leave the old value behind: it would be
        // resurrected from the store on the next load. Retry once, then surface the failure
        // so Save aborts instead of persisting a config that disagrees with the store.
        Exception? lastError = null;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                _secretStore.Delete(key);
                MarkSecretSynced(key, null);
                return;
            }
            catch (Exception ex)
            {
                lastError = ex;
            }
        }
        throw new InvalidOperationException(
            $"Failed to clear secret '{key}': {lastError?.Message}", lastError);
    }

    private void WriteConfigFileAtomic(string json)
    {
        var directory = Path.GetDirectoryName(ConfigFilePath) ?? ".";
        Directory.CreateDirectory(directory);
        var tempPath = Path.Combine(
            directory, $".{Path.GetFileName(ConfigFilePath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
            };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }
            using (var stream = new FileStream(tempPath, options))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            {
                writer.Write(json);
            }
            RestrictToCurrentUser(tempPath);
            File.Move(tempPath, ConfigFilePath, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* best effort */ }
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
            AppLogger.Shared.Warn($"Could not restrict config permissions: {ex.Message}", "Config");
        }
    }

    public IReadOnlyList<ScanExclusion> LoadExclusions()
    {
        try
        {
            if (!File.Exists(ConfigFilePath)) return ScanExclusionDefaults.CreateDefaultList();

            using var doc = JsonDocument.Parse(File.ReadAllText(ConfigFilePath));
            return ParseExclusions(doc.RootElement);
        }
        catch (Exception ex)
        {
            _diagnostics.Warn($"Failed to load exclusions: {ex.Message}", "Config");
            return ScanExclusionDefaults.CreateDefaultList();
        }
    }

    /// <summary>
    /// Loads the exclusion list from the embedded shipped config.json template. Used by the
    /// scanner when AppData has no exclusions yet, so the template never needs a loose file
    /// beside the executable.
    /// </summary>
    public static IReadOnlyList<ScanExclusion> LoadTemplateExclusions()
    {
        try
        {
            var json = ReadEmbeddedTemplateJson();
            if (json == null) return ScanExclusionDefaults.CreateDefaultList();

            using var doc = JsonDocument.Parse(json);
            return ParseExclusions(doc.RootElement);
        }
        catch (Exception ex)
        {
            AppServices.Diagnostics.Warn($"Failed to load template exclusions: {ex.Message}", "Config");
            return ScanExclusionDefaults.CreateDefaultList();
        }
    }

    private static IReadOnlyList<ScanExclusion> ParseExclusions(JsonElement root)
    {
        if (!root.TryGetProperty("ScanExclusions", out var arr) ||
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

    /// <summary>
    /// Reads the repository template from the assembly's embedded resource, never from a
    /// file beside the executable or in the working directory: a writable install folder
    /// could otherwise redirect every download to attacker-controlled repositories.
    /// </summary>
    private static string? ReadEmbeddedTemplateJson()
    {
        using var resource = typeof(ConfigStore).Assembly.GetManifestResourceStream("config.json");
        if (resource == null) return null;
        using var reader = new StreamReader(resource);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Reads the install-dir config.json (if present) and copies non-empty repository values and
    /// the initial exclusion list into <paramref name="target"/>. User preferences are untouched.
    /// </summary>
    private static void MergeFromTemplate(AppConfiguration target)
    {
        try
        {
            var json = ReadEmbeddedTemplateJson();
            if (json == null) return;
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
