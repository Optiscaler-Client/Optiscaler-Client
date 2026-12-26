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

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using OptiscalerClient.Models;
using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>
/// Schema-version, composition and round-trip guarantees for config.json. These tests run against
/// the real AppConfiguration/ConfigMigrator sources linked into this project.
/// </summary>
public sealed class ConfigSchemaMigrationTests
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };

    [Fact]
    public void NewConfiguration_UsesCurrentSchemaVersionAndUnchangedDefaults()
    {
        var config = new AppConfiguration();

        Assert.Equal(AppConfiguration.CurrentSchemaVersion, config.ConfigSchemaVersion);
        Assert.Equal(2, AppConfiguration.CurrentSchemaVersion);
        Assert.Equal("en", config.Language);
        Assert.Equal("hardware", config.RenderingModePreference);
        Assert.Equal(60, config.RenderFpsLimit);
        Assert.False(config.ShowExperimentalFeatures);
        Assert.True(config.Preferences.AnimationsEnabled);
        Assert.True(config.Defaults.AutoLatestOptiScalerDefault);
        Assert.Equal("stable", config.Defaults.DefaultOptiScalerChannel);
        Assert.Equal("HTTPS", config.Network.ProxyType);
        Assert.True(config.Network.UseSystemProxy);
        Assert.True(config.Migration.UpdateNotificationDismissed);
        Assert.True(double.IsNaN(config.UiState.WindowLeft));

        // Composed section instances are wired together, not detached copies.
        config.Experimental.ShowExperimentalFeatures = true;
        Assert.True(config.ShowExperimentalFeatures);
        config.UpdateNotifications.UpdateNotificationDismissed = false;
        Assert.False(config.Migration.UpdateNotificationDismissed);
        Assert.False(config.UpdateNotificationDismissed);
    }

    [Fact]
    public void LegacyUnversionedConfig_MigratesStepwiseToCurrentVersionWithoutLosingValues()
    {
        const string legacy = """
            {
              "Language": "tr",
              "Debug": true,
              "DefaultOptiScalerChannel": "nightly",
              "ShowExperimentalFeatures": true,
              "Network": { "UseSystemProxy": false, "ProxyHost": "proxy.test", "ProxyPort": 8080 },
              "ScanExclusions": [ { "Name": "Rule", "PathSegment": "rule", "PathRegex": "x" } ],
              "LastNotifiedUpdateVersion": "1.2.3",
              "UpdateNotificationDismissed": false,
              "WindowWidth": 1500,
              "FutureSetting": { "Enabled": true }
            }
            """;

        var root = Assert.IsType<JsonObject>(JsonNode.Parse(legacy));
        Assert.Equal(0, ConfigMigrator.ReadSchemaVersion(root));

        var changed = ConfigMigrator.Migrate(root);

        Assert.True(changed);
        Assert.Equal(AppConfiguration.CurrentSchemaVersion, ConfigMigrator.ReadSchemaVersion(root));
        Assert.Equal("tr", root["Language"]!.GetValue<string>());
        Assert.True(root["Debug"]!.GetValue<bool>());
        Assert.Equal("nightly", root["DefaultOptiScalerChannel"]!.GetValue<string>());
        Assert.True(root["ShowExperimentalFeatures"]!.GetValue<bool>());
        Assert.Equal("proxy.test", root["Network"]!["ProxyHost"]!.GetValue<string>());
        Assert.Equal(1500, root["WindowWidth"]!.GetValue<int>());
        Assert.True(root["FutureSetting"]!["Enabled"]!.GetValue<bool>());
        Assert.False(root.ContainsKey("Preferences"));
        Assert.False(root.ContainsKey("UiState"));
    }

    [Fact]
    public void VersionOneConfig_IsIncrementedToCurrentAndNewerVersionsAreLeftUntouched()
    {
        var v1 = new JsonObject
        {
            ["ConfigSchemaVersion"] = 1,
            ["Language"] = "de",
            ["FutureSetting"] = "keep"
        };

        Assert.True(ConfigMigrator.Migrate(v1));
        Assert.Equal(AppConfiguration.CurrentSchemaVersion, ConfigMigrator.ReadSchemaVersion(v1));
        Assert.Equal("de", v1["Language"]!.GetValue<string>());
        Assert.Equal("keep", v1["FutureSetting"]!.GetValue<string>());

        var current = new JsonObject
        {
            ["ConfigSchemaVersion"] = AppConfiguration.CurrentSchemaVersion,
            ["Language"] = "fr"
        };
        Assert.False(ConfigMigrator.Migrate(current));
        Assert.Equal(AppConfiguration.CurrentSchemaVersion, ConfigMigrator.ReadSchemaVersion(current));

        var newer = new JsonObject
        {
            ["ConfigSchemaVersion"] = 99,
            ["Language"] = "fr"
        };
        Assert.False(ConfigMigrator.Migrate(newer));
        Assert.Equal(99, ConfigMigrator.ReadSchemaVersion(newer));
    }

    [Fact]
    public void MigrateJsonString_OnlyReportsChangeWhenMigrationApplied()
    {
        const string legacy = """{"Language":"en"}""";

        var migrated = ConfigMigrator.MigrateJsonString(legacy, out var changed);
        Assert.True(changed);
        using (var doc = JsonDocument.Parse(migrated))
        {
            Assert.Equal(AppConfiguration.CurrentSchemaVersion,
                doc.RootElement.GetProperty("ConfigSchemaVersion").GetInt32());
        }

        var second = ConfigMigrator.MigrateJsonString(migrated, out var changedAgain);
        Assert.False(changedAgain);
        Assert.Equal(migrated, second);
    }

    [Fact]
    public void NestedComposedJson_FlattensIntoLegacyKeysAndReSerializesFlat()
    {
        const string composed = """
            {
              "Preferences": { "Language": "ja", "RenderFpsLimit": 144 },
              "ExperimentalSettings": { "ShowExperimentalFeatures": true },
              "Repositories": {
                "App": { "RepoOwner": "composed-owner", "RepoName": "composed-repo" }
              },
              "Scanning": {
                "ScanSources": { "ScanSteam": false, "UpscalerFilter": 2 },
                "ScanExclusions": [ { "Name": "Nested", "PathSegment": "nested_dir" } ]
              },
              "Connections": {
                "Values": { "UseSystemProxy": false, "ProxyType": "SOCKS5", "ProxyHost": "nested.proxy" }
              },
              "UpdateNotificationState": {
                "LastNotifiedUpdateVersion": "9.9.9",
                "UpdateNotificationDismissed": false
              },
              "UiState": { "WindowWidth": 1920, "HideGamesWithoutUpscaler": true }
            }
            """;

        var migrated = ConfigMigrator.MigrateJsonString(composed, out var changed);
        Assert.True(changed);
        var config = JsonSerializer.Deserialize<AppConfiguration>(migrated, SerializerOptions)!;

        Assert.Equal("ja", config.Language);
        Assert.Equal(144, config.RenderFpsLimit);
        Assert.True(config.ShowExperimentalFeatures);
        Assert.Equal("composed-repo", config.App.RepoName);
        Assert.False(config.ScanSources.ScanSteam);
        Assert.Equal(UpscalerFilterMode.SkipWithoutUpscaler, config.ScanSources.UpscalerFilter);
        Assert.Equal("nested_dir", Assert.Single(config.ScanExclusions).PathSegment);
        Assert.Equal("SOCKS5", config.Network.ProxyType);
        Assert.Equal("nested.proxy", config.Network.ProxyHost);
        Assert.Equal("9.9.9", config.LastNotifiedUpdateVersion);
        Assert.False(config.UpdateNotificationDismissed);
        Assert.Equal(1920, config.WindowWidth);
        Assert.True(config.HideGamesWithoutUpscaler);

        using var saved = JsonDocument.Parse(JsonSerializer.Serialize(config, SerializerOptions));
        foreach (var section in new[]
                 {
                     "Repositories", "Preferences", "Experimental", "ExperimentalSettings", "Defaults",
                     "Scanning", "Connections", "Migration", "UpdateNotificationState", "UiState"
                 })
        {
            Assert.False(saved.RootElement.TryGetProperty(section, out _),
                $"composed section '{section}' leaked into flat wire JSON");
        }
        Assert.Equal("ja", saved.RootElement.GetProperty("Language").GetString());
        Assert.Equal("composed-repo",
            saved.RootElement.GetProperty("App").GetProperty("RepoName").GetString());
    }

    [Fact]
    public void UnknownFieldsAtRootAndNestedSections_ArePreservedAcrossRoundTrip()
    {
        const string json = """
            {
              "Language": "en",
              "FutureRoot": { "Enabled": true, "Count": 3 },
              "Network": {
                "UseSystemProxy": false,
                "ProxyHost": "proxy.test",
                "FutureNetworkField": "keep-network"
              },
              "ScanSources": {
                "ScanSteam": false,
                "FutureScanSource": 42
              },
              "ScanExclusions": [
                { "Name": "Rule", "PathSegment": "rule", "FutureExclusion": "keep-exclusion" }
              ]
            }
            """;

        var config = JsonSerializer.Deserialize<AppConfiguration>(json, SerializerOptions);
        Assert.NotNull(config);
        var emitted = JsonSerializer.Serialize(config, SerializerOptions);
        using var doc = JsonDocument.Parse(emitted);
        var root = doc.RootElement;

        Assert.True(root.GetProperty("FutureRoot").GetProperty("Enabled").GetBoolean());
        Assert.Equal(3, root.GetProperty("FutureRoot").GetProperty("Count").GetInt32());
        Assert.Equal("keep-network",
            root.GetProperty("Network").GetProperty("FutureNetworkField").GetString());
        Assert.Equal(42, root.GetProperty("ScanSources").GetProperty("FutureScanSource").GetInt32());
        Assert.Equal("keep-exclusion",
            root.GetProperty("ScanExclusions")[0].GetProperty("FutureExclusion").GetString());
        Assert.Equal("proxy.test", root.GetProperty("Network").GetProperty("ProxyHost").GetString());
    }

    [Fact]
    public void SecretFields_AreIgnoredInFlatJson()
    {
        var config = new AppConfiguration
        {
            SteamGridDBApiKey = "sgdb-secret",
            LastCoverSearchApiKey = "cover-secret"
        };
        config.Network.ProxyPassword = "proxy-secret";

        var json = JsonSerializer.Serialize(config, SerializerOptions);
        Assert.DoesNotContain("sgdb-secret", json);
        Assert.DoesNotContain("cover-secret", json);
        Assert.DoesNotContain("proxy-secret", json);
        using var doc = JsonDocument.Parse(json);
        Assert.False(doc.RootElement.TryGetProperty("SteamGridDBApiKey", out _));
        Assert.False(doc.RootElement.TryGetProperty("LastCoverSearchApiKey", out _));
        Assert.False(doc.RootElement.GetProperty("Network").TryGetProperty("ProxyPassword", out _));

        // Secret fields are [JsonIgnore] in both directions; ConfigStore moves legacy plaintext
        // values through ISecretStore before they can reach the configuration object.
        var loaded = JsonSerializer.Deserialize<AppConfiguration>(
            """{"SteamGridDBApiKey":"k1","LastCoverSearchApiKey":"k2","Network":{"ProxyPassword":"p"}}""", SerializerOptions);
        Assert.NotNull(loaded);
        Assert.Equal(string.Empty, loaded!.SteamGridDBApiKey);
        Assert.Equal(string.Empty, loaded.LastCoverSearchApiKey);
        Assert.Null(loaded.Network.ProxyPassword);
    }

    [Fact]
    public void BundledConfig_RoundTripsLosslesslyAndGainsSchemaVersion()
    {
        var bundledPath = Path.Combine(AppContext.BaseDirectory, "Config", "config.json");
        var originalText = File.ReadAllText(bundledPath);
        using var original = JsonDocument.Parse(originalText);
        var config = JsonSerializer.Deserialize<AppConfiguration>(originalText, SerializerOptions);
        Assert.NotNull(config);

        var emitted = JsonSerializer.Serialize(config, SerializerOptions);
        using var saved = JsonDocument.Parse(emitted);

        AssertLegacySubset(original.RootElement, saved.RootElement, "root");
        Assert.Equal(AppConfiguration.CurrentSchemaVersion,
            saved.RootElement.GetProperty("ConfigSchemaVersion").GetInt32());
    }

    private static void AssertLegacySubset(JsonElement expected, JsonElement actual, string path)
    {
        if (expected.ValueKind == JsonValueKind.Object)
        {
            Assert.Equal(JsonValueKind.Object, actual.ValueKind);
            foreach (var property in expected.EnumerateObject())
            {
                Assert.True(actual.TryGetProperty(property.Name, out var child),
                    $"bundled key '{path}.{property.Name}' was dropped");
                AssertLegacySubset(property.Value, child, $"{path}.{property.Name}");
            }
            return;
        }
        if (expected.ValueKind == JsonValueKind.Array)
        {
            var expectedItems = expected.EnumerateArray().ToList();
            var actualItems = actual.EnumerateArray().ToList();
            Assert.Equal(expectedItems.Count, actualItems.Count);
            for (var i = 0; i < expectedItems.Count; i++)
                AssertLegacySubset(expectedItems[i], actualItems[i], $"{path}[{i}]");
            return;
        }
        Assert.True(JsonElement.DeepEquals(expected, actual),
            $"bundled key '{path}' changed value: {expected.GetRawText()} -> {actual.GetRawText()}");
    }
}
