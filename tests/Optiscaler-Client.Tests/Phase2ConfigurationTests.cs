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
using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>
/// Golden compatibility checks for the flat config.json wire format after the composition split.
/// The composed settings types are internal data owners; the JSON must remain unchanged.
/// </summary>
public sealed class Phase2ConfigurationTests
{
    private const string LegacyConfig = """
        {
          "App": { "RepoOwner": "old-owner", "RepoName": "old-repo" },
          "Language": "de",
          "Debug": true,
          "DefaultProfileName": "legacy-profile",
          "AnimationsEnabled": false,
          "PreferGridView": false,
          "ShowExperimentalFeatures": true,
          "HideGamesWithoutUpscaler": true,
          "ShowOnlyInstalled": true,
          "ShowOnlyFavorites": true,
          "DefaultGpuId": "gpu-1",
          "HasShownInitialScanPrompt": true,
          "HasCompletedInitialScan": true,
          "ScanDriveRoots": ["D:\\Games", "/mnt/games"],
          "WindowWidth": 1440.5,
          "WindowHeight": 900.0,
          "WindowMaximized": true,
          "WindowLeft": 12.0,
          "WindowTop": 34.0,
          "DefaultExtrasVersion": "FSR_4.0.2c",
          "DefaultExtrasVariant": 1,
          "DefaultOptiScalerVersion": "v1.2.3",
          "AutoLatestOptiScalerDefault": false,
          "DefaultOptiScalerChannel": "beta",
          "DefaultFakenvapiVersion": "none",
          "DefaultDlssNrOnAmdMode": "daniel-only",
          "DefaultDlssNrOnAmdWrapperVersion": "legacy-wrapper",
          "DefaultAmdNrBridgeVersion": "bridge-1",
          "DefaultUpscalingQualityPreset": 3,
          "DefaultUpscalingCustomRatio": 1.7,
          "DefaultOutputUpscalerBackend": 2,
          "Fsr4SwapAskEveryTime": false,
          "Fsr4SwapDefaultFileKeys": ["a.dll", "b.dll"],
          "ScanSources": { "ScanSteam": false, "ScanLutris": true, "UpscalerFilter": 2,
                           "CustomFolders": ["/custom"] },
          "SteamGridDBApiKey": "key",
          "LastCoverSearchApiKey": "last-key",
          "ScanExclusions": [ { "Name": "Legacy", "PathSegment": "legacy_dir", "PathRegex": "x" } ],
          "CustomOptiScalerVersions": ["custom-1"],
          "CustomExtrasVersions": ["extras-1"],
          "CustomExtrasVariants": { "extras-1": 1 },
          "Network": { "UseSystemProxy": false, "ProxyType": "SOCKS5", "ProxyHost": "proxy.test",
                       "ProxyPort": 1080, "ProxyRequiresAuth": true, "ProxyUsername": "u",
                       "ProxyPassword": "p" },
          "LastMigratedAppVersion": "1.0.8",
          "LastSeenAppVersion": "1.0.8",
          "HasSeenQuickTour": true,
          "LastApiCheckTime": "2026-01-02T03:04:05Z",
          "LastCompatListCheckTime": "2026-01-03T03:04:05Z",
          "LastRenodxModsCheckTime": "2026-01-04T03:04:05Z",
          "LastNotifiedUpdateVersion": "1.0.9",
          "UpdateNotificationDismissed": false,
          "RenderingModePreference": "software",
          "ForcedSoftwareRenderingActive": true,
          "NotifiedAboutSoftwareRendering": true,
          "UncleanShutdownStreak": 2,
          "RunInProgress": true,
          "RenderFpsLimit": 120
        }
        """;

    [Fact]
    public void OldConfig_RoundTripsEveryLegacyJsonKey()
    {
        var original = JsonDocument.Parse(LegacyConfig).RootElement;
        var config = JsonSerializer.Deserialize<AppConfiguration>(LegacyConfig);
        Assert.NotNull(config);

        // Values landed in the composed settings objects, not just in compatibility shims.
        Assert.Equal("de", config!.Preferences.Language);
        Assert.Equal("beta", config.Defaults.DefaultOptiScalerChannel);
        Assert.Equal("legacy_dir", config.Scanning.ScanExclusions[0].PathSegment);
        Assert.Equal("SOCKS5", config.Connections.Values.ProxyType);
        Assert.Equal("1.0.8", config.Migration.LastMigratedAppVersion);
        Assert.Equal("gpu-1", config.UiState.DefaultGpuId);

        var saved = JsonDocument.Parse(JsonSerializer.Serialize(config)).RootElement;

        foreach (var property in original.EnumerateObject())
        {
            if (IsSecretPath(property.Name))
            {
                Assert.False(saved.TryGetProperty(property.Name, out _),
                    $"secret key '{property.Name}' must not be serialized");
                continue;
            }
            Assert.True(saved.TryGetProperty(property.Name, out var actual),
                $"legacy key '{property.Name}' was dropped");
            AssertLegacyValue(property.Name, property.Value, actual);
        }

        Assert.False(saved.TryGetProperty("SteamGridDBApiKey", out _));
        Assert.False(saved.TryGetProperty("LastCoverSearchApiKey", out _));
        Assert.False(saved.GetProperty("Network").TryGetProperty("ProxyPassword", out _));

        foreach (var composed in new[]
                 { "Repositories", "Preferences", "Defaults", "Scanning", "Connections", "Migration", "UiState" })
            Assert.False(saved.TryGetProperty(composed, out _), $"internal settings '{composed}' leaked into JSON");
    }

    private static bool IsSecretPath(string path) => path is
        "SteamGridDBApiKey" or "LastCoverSearchApiKey" or "Network.ProxyPassword";

    /// <summary>Compares only keys the old file actually had; newly materialized defaults are fine.</summary>
    private static void AssertLegacyValue(string path, JsonElement expected, JsonElement actual)
    {
        if (expected.ValueKind == JsonValueKind.Object)
        {
            Assert.Equal(JsonValueKind.Object, actual.ValueKind);
            foreach (var child in expected.EnumerateObject())
            {
                var childPath = $"{path}.{child.Name}";
                if (IsSecretPath(childPath))
                {
                    Assert.False(actual.TryGetProperty(child.Name, out _),
                        $"secret key '{childPath}' must not be serialized");
                    continue;
                }
                Assert.True(actual.TryGetProperty(child.Name, out var childActual),
                    $"legacy key '{childPath}' was dropped");
                AssertLegacyValue(childPath, child.Value, childActual);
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
    public void UnknownFieldsAndMissingSections_KeepComposedDefaults()
    {
        var config = JsonSerializer.Deserialize<AppConfiguration>("""{"Unexpected":123,"Debug":true}""");

        Assert.NotNull(config);
        Assert.True(config!.Debug);
        Assert.Equal("en", config.Preferences.Language);
        Assert.True(config.Defaults.AutoLatestOptiScalerDefault);
        Assert.Equal("stable", config.Defaults.DefaultOptiScalerChannel);
        Assert.Equal(60, config.Preferences.RenderFpsLimit);
        Assert.True(config.Scanning.ScanSources.ScanSteam);
        Assert.True(config.Connections.Values.UseSystemProxy);
        Assert.True(config.Migration.UpdateNotificationDismissed);
        Assert.True(double.IsNaN(config.UiState.WindowLeft));
    }

    [Fact]
    public void FlatProperties_AreViewsOverComposedSettings()
    {
        var config = new AppConfiguration();

        config.Defaults.DefaultOptiScalerChannel = "nightly";
        config.Preferences.Language = "fr";
        config.Scanning.SteamGridDBApiKey = "new-key";
        config.Migration.LastMigratedAppVersion = "2.0.0";
        config.UiState.WindowLeft = 42;

        Assert.Equal("nightly", config.DefaultOptiScalerChannel);
        Assert.Equal("fr", config.Language);
        Assert.Equal("new-key", config.SteamGridDBApiKey);
        Assert.Equal("2.0.0", config.LastMigratedAppVersion);
        Assert.Equal(42, config.WindowLeft);

        config.DefaultOptiScalerChannel = "stable";
        config.Language = "en";
        config.WindowLeft = 7;
        Assert.Equal("stable", config.Defaults.DefaultOptiScalerChannel);
        Assert.Equal("en", config.Preferences.Language);
        Assert.Equal(7, config.UiState.WindowLeft);
    }

    [Fact]
    public void ScanExclusionDefaults_IsTheSingleFallbackList()
    {
        using var fixture = new TempDirectoryFixture("phase2-defaults");
        var store = new ConfigStore(Path.Combine(fixture.Root, "missing.json"));
        var service = new ExclusionService(store);

        Assert.Equal(ScanExclusionDefaults.CreateDefaultList().Count, service.Exclusions.Count);
        Assert.Equal(5, service.Exclusions.Count);
        Assert.Contains(service.Exclusions, e => e.PathRegex == @"[/\\]Proton[ \-]");
    }
}
