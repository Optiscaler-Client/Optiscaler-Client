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
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests;

/// <summary>End-to-end ConfigStore checks for schema migration, unknown fields and flat wire output.</summary>
public sealed class ConfigStoreSchemaMigrationTests
{
    private static ConfigStore CreateStore(TempDirectoryFixture fixture, string? json = null)
    {
        var configPath = Path.Combine(fixture.Root, "config.json");
        if (json != null) File.WriteAllText(configPath, json);
        return new ConfigStore(
            configPath,
            new UiStateStore(Path.Combine(fixture.Root, "ui-state.json")),
            runtimeState: new AppRuntimeState(fixture.Root),
            secretStore: new InMemorySecretStore());
    }

    [Fact]
    public void Load_LegacyConfig_PersistsMigratedSchemaVersionAndPreservesUnknownFields()
    {
        using var fixture = new TempDirectoryFixture("schema-legacy");
        const string legacy = """
            {
              "Language": "de",
              "Debug": true,
              "FutureSetting": { "Enabled": true, "Threshold": 4 },
              "Network": { "UseSystemProxy": false, "ProxyHost": "proxy.test", "FutureNetwork": "n" },
              "ScanSources": { "ScanSteam": false, "FutureSource": 7 }
            }
            """;
        var store = CreateStore(fixture, legacy);

        var config = store.Load();

        Assert.Equal(AppConfiguration.CurrentSchemaVersion, config.ConfigSchemaVersion);
        Assert.Equal("de", config.Language);
        Assert.True(config.Debug);
        Assert.Equal("proxy.test", config.Network.ProxyHost);

        var rewritten = JsonDocument.Parse(File.ReadAllText(store.ConfigFilePath)).RootElement;
        Assert.Equal(AppConfiguration.CurrentSchemaVersion,
            rewritten.GetProperty("ConfigSchemaVersion").GetInt32());
        Assert.True(rewritten.GetProperty("FutureSetting").GetProperty("Enabled").GetBoolean());
        Assert.Equal(4, rewritten.GetProperty("FutureSetting").GetProperty("Threshold").GetInt32());
        Assert.Equal("n", rewritten.GetProperty("Network").GetProperty("FutureNetwork").GetString());
        Assert.Equal(7, rewritten.GetProperty("ScanSources").GetProperty("FutureSource").GetInt32());
    }

    [Fact]
    public void Load_ComposedNestedConfig_NormalizesToFlatFileAndSaveKeepsFlatOutput()
    {
        using var fixture = new TempDirectoryFixture("schema-composed");
        const string composed = """
            {
              "ConfigSchemaVersion": 1,
              "Preferences": { "Language": "fr", "PreferGridView": false },
              "Experimental": { "ShowExperimentalFeatures": true },
              "Scanning": { "ScanSources": { "ScanLutris": false },
                            "ScanExclusions": [ { "Name": "Nested", "PathSegment": "nested" } ] },
              "Connections": { "Values": { "UseSystemProxy": false, "ProxyType": "SOCKS5" } },
              "UiState": { "WindowHeight": 1000 }
            }
            """;
        var store = CreateStore(fixture, composed);

        var config = store.Load();
        Assert.Equal("fr", config.Language);
        Assert.False(config.PreferGridView);
        Assert.True(config.ShowExperimentalFeatures);
        Assert.False(config.ScanSources.ScanLutris);
        Assert.Equal("SOCKS5", config.Network.ProxyType);
        Assert.Equal(1000, config.WindowHeight);
        Assert.Equal(AppConfiguration.CurrentSchemaVersion, config.ConfigSchemaVersion);

        var normalized = File.ReadAllText(store.ConfigFilePath);
        using (var doc = JsonDocument.Parse(normalized))
        {
            var root = doc.RootElement;
            Assert.Equal(AppConfiguration.CurrentSchemaVersion,
                root.GetProperty("ConfigSchemaVersion").GetInt32());
            Assert.Equal("fr", root.GetProperty("Language").GetString());
            Assert.Equal("SOCKS5", root.GetProperty("Network").GetProperty("ProxyType").GetString());
            Assert.False(root.TryGetProperty("Preferences", out _));
            Assert.False(root.TryGetProperty("Connections", out _));
            Assert.False(root.TryGetProperty("UiState", out _));
        }

        config.Language = "it";
        store.Save(config);
        using var saved = JsonDocument.Parse(File.ReadAllText(store.ConfigFilePath));
        Assert.Equal("it", saved.RootElement.GetProperty("Language").GetString());
        Assert.False(saved.RootElement.TryGetProperty("Preferences", out _));
        Assert.False(saved.RootElement.TryGetProperty("Scanning", out _));
        Assert.False(saved.RootElement.TryGetProperty("UiState", out _));
    }

    [Fact]
    public void Save_BumpsZeroSchemaVersionAndPreservesUnknownFieldsAfterLoad()
    {
        using var fixture = new TempDirectoryFixture("schema-unknown");
        const string json = """
            {
              "ConfigSchemaVersion": 0,
              "Language": "en",
              "FutureRoot": "keep",
              "Network": { "FutureNetwork": "keep-network" },
              "ScanSources": { "FutureScan": "keep-scan" },
              "ScanExclusions": [ { "Name": "R", "PathSegment": "r", "FutureExclusion": "keep-exclusion" } ]
            }
            """;
        var store = CreateStore(fixture, json);
        var config = store.Load();
        Assert.Equal(AppConfiguration.CurrentSchemaVersion, config.ConfigSchemaVersion);

        config.Debug = true;
        store.Save(config);

        using var saved = JsonDocument.Parse(File.ReadAllText(store.ConfigFilePath));
        var root = saved.RootElement;
        Assert.Equal(AppConfiguration.CurrentSchemaVersion,
            root.GetProperty("ConfigSchemaVersion").GetInt32());
        Assert.Equal("keep", root.GetProperty("FutureRoot").GetString());
        Assert.Equal("keep-network", root.GetProperty("Network").GetProperty("FutureNetwork").GetString());
        Assert.Equal("keep-scan", root.GetProperty("ScanSources").GetProperty("FutureScan").GetString());
        Assert.Equal("keep-exclusion",
            root.GetProperty("ScanExclusions")[0].GetProperty("FutureExclusion").GetString());
        Assert.True(root.GetProperty("Debug").GetBoolean());
    }

    [Fact]
    public void UiStateFile_RemainsNewerSourceOfTruthAndPreservesUnknownFields()
    {
        using var fixture = new TempDirectoryFixture("schema-uistate");
        const string configJson = """
            { "ConfigSchemaVersion": 2, "WindowWidth": 111, "WindowHeight": 222 }
            """;
        var statePath = Path.Combine(fixture.Root, "ui-state.json");
        File.WriteAllText(statePath, """
            { "WindowWidth": 1600, "WindowHeight": 900, "HideGamesWithoutUpscaler": true,
              "FutureUiState": "keep" }
            """);
        var store = CreateStore(fixture, configJson);

        var config = store.Load();
        Assert.Equal(1600, config.WindowWidth);
        Assert.Equal(900, config.WindowHeight);
        Assert.True(config.HideGamesWithoutUpscaler);
        Assert.Equal("keep", config.UiState.ExtensionData!["FutureUiState"].GetString());

        config.WindowLeft = 25;
        store.Save(config);

        using var state = JsonDocument.Parse(File.ReadAllText(statePath));
        Assert.Equal(1600, state.RootElement.GetProperty("WindowWidth").GetDouble());
        Assert.Equal(25, state.RootElement.GetProperty("WindowLeft").GetDouble());
        Assert.Equal("keep", state.RootElement.GetProperty("FutureUiState").GetString());
        Assert.DoesNotContain("Language", File.ReadAllText(statePath));
    }

    [Fact]
    public void MissingConfig_InitialFileHasCurrentSchemaVersion()
    {
        using var fixture = new TempDirectoryFixture("schema-fresh");
        var store = CreateStore(fixture);

        var config = store.Load();

        Assert.Equal(AppConfiguration.CurrentSchemaVersion, config.ConfigSchemaVersion);
        Assert.True(File.Exists(store.ConfigFilePath));
        using var doc = JsonDocument.Parse(File.ReadAllText(store.ConfigFilePath));
        Assert.Equal(AppConfiguration.CurrentSchemaVersion,
            doc.RootElement.GetProperty("ConfigSchemaVersion").GetInt32());
    }
}
