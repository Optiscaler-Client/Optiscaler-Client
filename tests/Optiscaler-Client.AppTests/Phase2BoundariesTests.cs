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

/// <summary>End-to-end checks of the real ConfigStore/exclusion/platform wiring in the app build.</summary>
public sealed class Phase2BoundariesTests
{
    private const string OldConfig = """
        {
          "Language": "ja",
          "Debug": true,
          "WindowWidth": 1600,
          "WindowHeight": 900,
          "WindowLeft": 10,
          "WindowTop": 20,
          "HideGamesWithoutUpscaler": true,
          "DefaultOptiScalerVersion": "v0.9.0",
          "AutoLatestOptiScalerDefault": false,
          "DefaultOptiScalerChannel": "nightly",
          "RenderingModePreference": "software",
          "ScanSources": { "ScanSteam": false, "ScanHeroic": false },
          "ScanExclusions": [ { "Name": "Only Rule", "PathSegment": "only_rule" } ],
          "Network": { "UseSystemProxy": false, "ProxyType": "SOCKS5", "ProxyHost": "old.proxy" },
          "LastMigratedAppVersion": "0.9.0",
          "UpdateNotificationDismissed": false,
          "RenderFpsLimit": 90
        }
        """;

    private static ConfigStore Store(string root, string json, out string configPath)
    {
        Directory.CreateDirectory(root);
        configPath = Path.Combine(root, "config.json");
        File.WriteAllText(configPath, json);
        return new ConfigStore(configPath);
    }

    [Fact]
    public void RealConfigStore_LoadsAndSavesOldConfigWithoutLosingKeys()
    {
        using var fixture = new TempDirectoryFixture("phase2-old-config");
        var store = Store(fixture.Root, OldConfig, out var configPath);
        var config = store.Load();

        Assert.Equal("ja", config.Language);
        Assert.Equal("nightly", config.Defaults.DefaultOptiScalerChannel);
        Assert.Equal("old.proxy", config.Network.ProxyHost);
        Assert.Equal("0.9.0", config.Migration.LastMigratedAppVersion);
        Assert.True(config.UiState.HideGamesWithoutUpscaler);

        store.Save(config);
        using var saved = JsonDocument.Parse(File.ReadAllText(configPath));
        var original = JsonDocument.Parse(OldConfig).RootElement;
        foreach (var property in original.EnumerateObject())
        {
            Assert.True(saved.RootElement.TryGetProperty(property.Name, out var actual),
                $"legacy key '{property.Name}' was dropped");
            AssertLegacyValue(property.Name, property.Value, actual);
        }
        Assert.False(saved.RootElement.TryGetProperty("UiState", out _));
        var uiStateJson = File.ReadAllText(Path.Combine(fixture.Root, "ui-state.json"));
        Assert.Contains("WindowWidth", uiStateJson);
        Assert.DoesNotContain("Language", uiStateJson);
    }

    private static void AssertLegacyValue(string path, JsonElement expected, JsonElement actual)
    {
        if (expected.ValueKind == JsonValueKind.Object)
        {
            Assert.Equal(JsonValueKind.Object, actual.ValueKind);
            foreach (var child in expected.EnumerateObject())
            {
                Assert.True(actual.TryGetProperty(child.Name, out var childActual),
                    $"legacy key '{path}.{child.Name}' was dropped");
                AssertLegacyValue($"{path}.{child.Name}", child.Value, childActual);
            }
            return;
        }

        if (expected.ValueKind == JsonValueKind.Array)
        {
            Assert.Equal(JsonValueKind.Array, actual.ValueKind);
            var expectedItems = expected.EnumerateArray().ToList();
            var actualItems = actual.EnumerateArray().ToList();
            Assert.Equal(expectedItems.Count, actualItems.Count);
            for (var i = 0; i < expectedItems.Count; i++)
                AssertLegacyValue($"{path}[{i}]", expectedItems[i], actualItems[i]);
            return;
        }

        Assert.True(JsonElement.DeepEquals(expected, actual),
            $"legacy key '{path}' changed value: {expected.GetRawText()} -> {actual.GetRawText()}");
    }

    [Fact]
    public void RealConfigStore_ExclusionServiceReadsTheSameFile()
    {
        using var fixture = new TempDirectoryFixture("phase2-exclusions");
        var store = Store(fixture.Root, OldConfig, out _);
        var service = new ExclusionService(store);

        var rule = Assert.Single(service.Exclusions);
        Assert.Equal("Only Rule", rule.Name);
        Assert.True(service.IsExcluded(new Game { Name = "Other", InstallPath = "/games/ONLY_RULE/bin" }));
        Assert.False(service.IsExcluded(new Game { Name = "Other", InstallPath = "/games/elsewhere" }));
    }

    [Fact]
    public void RealConfigStore_MissingConfigFallsBackToTheCanonicalDefaultList()
    {
        using var fixture = new TempDirectoryFixture("phase2-missing");
        var store = new ConfigStore(Path.Combine(fixture.Root, "missing.json"));
        var service = new ExclusionService(store);

        Assert.Equal(5, service.Exclusions.Count);
        Assert.True(service.IsExcluded(new Game { Name = "Proton", InstallPath = "/steamapps/common/Proton 9.0" }));
    }

    [PlatformFact(TestPlatform.Windows)]
    public void PlatformCapabilities_ReportsWindowsFeatures()
    {
        var capabilities = PlatformServiceFactory.CreatePlatformCapabilities();

        Assert.True(capabilities.SupportsXbox);
        Assert.False(capabilities.SupportsLutris);
        Assert.True(capabilities.SupportsDlssNrOnAmd);
        Assert.True(capabilities.SupportsAmdNrBridge);
        Assert.True(capabilities.SupportsDefenderExclusion);
        Assert.False(capabilities.SupportsDesktopIntegration);
    }

    [PlatformFact(TestPlatform.Linux)]
    public void PlatformCapabilities_ReportsLinuxFeatures()
    {
        var capabilities = PlatformServiceFactory.CreatePlatformCapabilities();

        Assert.False(capabilities.SupportsXbox);
        Assert.True(capabilities.SupportsLutris);
        Assert.True(capabilities.SupportsDlssNrOnAmd);
        Assert.False(capabilities.SupportsAmdNrBridge);
        Assert.False(capabilities.SupportsDefenderExclusion);
        Assert.True(capabilities.SupportsDesktopIntegration);
    }
}
