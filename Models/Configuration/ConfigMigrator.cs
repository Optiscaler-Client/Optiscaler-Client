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

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace OptiscalerClient.Models;

/// <summary>
/// Step-wise migration pipeline for <c>config.json</c>. Migrations operate on the raw JSON tree
/// so unknown fields survive untouched, and composed section objects are flattened into the
/// legacy wire keys before deserialization.
/// </summary>
public static class ConfigMigrator
{
    public const int CurrentSchemaVersion = AppConfiguration.CurrentSchemaVersion;

    private static readonly string[] RepositoryKeys =
    [
        "App", "OptiScaler", "OptiScalerBetas", "OptiScalerNightly", "Streamline",
        "OptiScalerExtras", "OptiScalerExtrasFp8", "Fakenvapi", "HelixSR", "NukemFG",
        "OptiPatcher", "XeFGUnlock", "DlssEnablerMirror"
    ];

    private static readonly string[] PreferenceKeys =
    [
        "Language", "Debug", "DefaultProfileName", "AnimationsEnabled", "PreferGridView",
        "RenderingModePreference", "ForcedSoftwareRenderingActive", "NotifiedAboutSoftwareRendering",
        "UncleanShutdownStreak", "RunInProgress", "RenderFpsLimit"
    ];

    private static readonly string[] ComponentDefaultKeys =
    [
        "DefaultExtrasVersion", "DefaultExtrasVariant", "DefaultOptiScalerVersion",
        "AutoLatestOptiScalerDefault", "DefaultOptiScalerChannel", "DefaultOptiPatcherVersion",
        "DefaultFakenvapiVersion", "DefaultHelixSRVersion", "DefaultNukemFGVersion",
        "DefaultRenodxVersion", "DefaultInjectionMethod", "DefaultDxgiSpoofing",
        "DefaultDlssNrOnAmdMode", "DefaultDlssNrOnAmdDanielVersion",
        "DefaultDlssNrOnAmdWrapperVersion", "DefaultAmdNrBridgeVersion",
        "DefaultUpscalingQualityPreset", "DefaultUpscalingCustomRatio",
        "DefaultOutputUpscalerBackend", "DefaultFrameGenerationSettings",
        "Fsr4SwapAskEveryTime", "Fsr4SwapDefaultFileKeys", "CustomOptiScalerVersions",
        "CustomExtrasVersions", "CustomExtrasVariants"
    ];

    private static readonly string[] ScanKeys =
    [
        "ScanSources", "SteamGridDBApiKey", "LastCoverSearchApiKey", "ScanExclusions"
    ];

    private static readonly string[] UiStateKeys =
    [
        "HideGamesWithoutUpscaler", "ShowOnlyInstalled", "ShowOnlyFavorites", "DefaultGpuId",
        "HasShownInitialScanPrompt", "HasCompletedInitialScan", "ScanDriveRoots",
        "WindowWidth", "WindowHeight", "WindowMaximized", "WindowLeft", "WindowTop"
    ];

    private static readonly string[] UpdateNotificationKeys =
    [
        "LastNotifiedUpdateVersion", "UpdateNotificationDismissed"
    ];

    private static readonly string[] MigrationKeys =
    [
        "LastMigratedAppVersion", "LastSeenAppVersion", "HasSeenQuickTour",
        "LastApiCheckTime", "LastCompatListCheckTime", "LastRenodxModsCheckTime"
    ];

    /// <summary>
    /// Migrates a raw config JSON string in-place. Returns the migrated JSON (the original string
    /// when no migration was required) and reports whether the caller should persist it.
    /// </summary>
    public static string MigrateJsonString(string rawJson, out bool changed)
    {
        if (JsonNode.Parse(rawJson) is not JsonObject root)
            throw new JsonException("Configuration root must be a JSON object.");

        changed = Migrate(root);
        if (!changed) return rawJson;

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
            root.WriteTo(writer);
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// Applies every migration step up to <see cref="CurrentSchemaVersion"/> to <paramref name="root"/>.
    /// Returns <c>true</c> when the tree was modified.
    /// </summary>
    public static bool Migrate(JsonObject root)
    {
        ArgumentNullException.ThrowIfNull(root);

        var changed = FlattenComposedSections(root);
        var version = ReadSchemaVersion(root);
        if (version > CurrentSchemaVersion)
            return changed;

        for (var next = Math.Max(version, 0) + 1; next <= CurrentSchemaVersion; next++)
            changed |= ApplyStep(root, next);

        var versionNode = JsonValue.Create(CurrentSchemaVersion);
        var current = root["ConfigSchemaVersion"];
        if (current is null || !JsonNode.DeepEquals(current, versionNode))
        {
            root["ConfigSchemaVersion"] = versionNode;
            changed = true;
        }
        return changed;
    }

    public static int ReadSchemaVersion(JsonObject root)
    {
        if (!root.TryGetPropertyValue("ConfigSchemaVersion", out var node) || node is null)
            return 0;
        if (node is JsonValue value)
        {
            if (value.TryGetValue<int>(out var number)) return number;
            if (value.TryGetValue<long>(out var longNumber) && longNumber <= int.MaxValue)
                return (int)longNumber;
            if (value.TryGetValue<string>(out var text) && int.TryParse(text, out var parsed))
                return parsed;
        }
        return 0;
    }

    /// <summary>
    /// Step 1: legacy unversioned flat config. Step 2: composed settings model, still written in the
    /// flat wire format. Kept as separate switch cases so future schema bumps append a step.
    /// </summary>
    private static bool ApplyStep(JsonObject root, int targetVersion)
    {
        switch (targetVersion)
        {
            case 1:
                // Legacy v0 accepted null nested objects; dropping them lets DTO defaults apply.
                if (root["Network"] is null && root.ContainsKey("Network")) root.Remove("Network");
                if (root["ScanSources"] is null && root.ContainsKey("ScanSources")) root.Remove("ScanSources");
                if (root["ScanExclusions"] is null && root.ContainsKey("ScanExclusions")) root.Remove("ScanExclusions");
                return false;
            case 2:
                // v2 is the composed-settings schema. Wire keys stay flat, so no key rewrite is needed.
                return false;
            default:
                return false;
        }
    }

    private static bool FlattenComposedSections(JsonObject root)
    {
        var changed = false;

        changed |= FlattenContainer(root, "Repositories", RepositoryKeys);
        changed |= FlattenContainer(root, "RepositoryCatalog", RepositoryKeys);
        changed |= FlattenContainer(root, "Preferences", PreferenceKeys);
        changed |= FlattenContainer(root, "UserPreferences", PreferenceKeys);
        changed |= FlattenContainer(root, "Experimental", ["ShowExperimentalFeatures"]);
        changed |= FlattenContainer(root, "ExperimentalSettings", ["ShowExperimentalFeatures"]);
        changed |= FlattenContainer(root, "Defaults", ComponentDefaultKeys);
        changed |= FlattenContainer(root, "ComponentDefaults", ComponentDefaultKeys);
        changed |= FlattenContainer(root, "Scanning", ScanKeys);
        changed |= FlattenContainer(root, "ScanSettings", ScanKeys);
        changed |= FlattenContainer(root, "Migration", [.. MigrationKeys, .. UpdateNotificationKeys]);
        changed |= FlattenContainer(root, "MigrationState", [.. MigrationKeys, .. UpdateNotificationKeys]);
        changed |= FlattenContainer(root, "UpdateNotification", UpdateNotificationKeys);
        changed |= FlattenContainer(root, "UpdateNotificationState", UpdateNotificationKeys);
        changed |= FlattenContainer(root, "UpdateNotifications", UpdateNotificationKeys);
        changed |= FlattenContainer(root, "UiState", UiStateKeys);

        // Connections/NetworkSettings wrap the proxy object under "Values" (or expose it directly).
        changed |= FlattenNetworkContainer(root, "Connections");
        changed |= FlattenNetworkContainer(root, "NetworkSettings");
        return changed;
    }

    private static bool FlattenNetworkContainer(JsonObject root, string containerName)
    {
        if (!root.TryGetPropertyValue(containerName, out var node) || node is not JsonObject container)
            return false;

        JsonObject? network = null;
        if (container.TryGetPropertyValue("Values", out var values) && values is JsonObject valuesObject)
            network = valuesObject.DeepClone() as JsonObject;
        else if (container.TryGetPropertyValue("Network", out var networkNode) && networkNode is JsonObject networkObject)
            network = networkObject.DeepClone() as JsonObject;
        else
            network = container.DeepClone() as JsonObject;

        root.Remove(containerName);
        if (network is null) return true;
        if (!root.ContainsKey("Network"))
            root["Network"] = network;
        return true;
    }

    private static bool FlattenContainer(JsonObject root, string containerName, IReadOnlyList<string> knownKeys)
    {
        if (!root.TryGetPropertyValue(containerName, out var node) || node is not JsonObject container)
            return false;

        var snapshot = container.DeepClone() as JsonObject;
        root.Remove(containerName);
        if (snapshot is null) return true;

        foreach (var pair in snapshot)
        {
            if (pair.Key == "Notifications" && pair.Value is JsonObject notifications)
            {
                foreach (var notification in notifications)
                {
                    if (!root.ContainsKey(notification.Key))
                        root[notification.Key] = notification.Value?.DeepClone();
                }
                continue;
            }

            // Flat legacy keys take precedence over composed-section duplicates.
            if (!root.ContainsKey(pair.Key))
                root[pair.Key] = pair.Value?.DeepClone();
        }
        return true;
    }
}
