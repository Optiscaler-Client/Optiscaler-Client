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
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using OptiscalerClient.Models;
using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>
/// The shipped config.json and the persisted DTOs are a compatibility contract: a missing
/// default or a silently dropped field can change install decisions without any UI change.
/// </summary>
public sealed class ConfigurationDeserializationTests
{
    private static string BundledConfigPath => Path.Combine(AppContext.BaseDirectory, "Config", "config.json");

    [Fact]
    public void BundledConfig_DeserializesIntoAppConfigurationWithExpectedDefaults()
    {
        Assert.True(File.Exists(BundledConfigPath));
        var config = JsonSerializer.Deserialize<AppConfiguration>(File.ReadAllText(BundledConfigPath));

        Assert.NotNull(config);
        Assert.Equal("Optiscaler-Client", config!.App.RepoOwner);
        Assert.Equal("OptiScaler", config.OptiScaler.RepoName);
        Assert.Equal("OptiScaler-nightly", config.OptiScalerNightly.RepoName);
        Assert.Equal("OptiScaler-DlssEnabler", config.DlssEnablerMirror.RepoName);
        Assert.NotEmpty(config.ScanExclusions);
        Assert.Equal("", config.SteamGridDBApiKey);
        Assert.False(config.Debug);

        // Defaults must survive a config that doesn't mention them at all.
        Assert.Equal("en", config.Language);
        Assert.Equal("HTTPS", config.Network.ProxyType);
        Assert.True(config.Network.UseSystemProxy);
        Assert.Equal(60, config.RenderFpsLimit);
        Assert.True(config.AutoLatestOptiScalerDefault);
        Assert.Equal("stable", config.DefaultOptiScalerChannel);
        Assert.True(config.Fsr4SwapAskEveryTime);
        Assert.Equal("hardware", config.RenderingModePreference);
    }

    [Fact]
    public void EmptyAndUnknownFields_FallBackToDefaultsWithoutThrowing()
    {
        var empty = JsonSerializer.Deserialize<AppConfiguration>("{}");
        Assert.NotNull(empty);
        Assert.Equal("en", empty!.Language);
        Assert.True(empty.ScanSources.ScanSteam);
        Assert.Equal(720, empty.WindowHeight);
        Assert.True(double.IsNaN(empty.WindowLeft));
        Assert.NotNull(empty.Network);

        var withUnknown = JsonSerializer.Deserialize<AppConfiguration>("{\"Unexpected\":123,\"Debug\":true}");
        Assert.NotNull(withUnknown);
        Assert.True(withUnknown!.Debug);
        Assert.Equal("en", withUnknown.Language);
    }

    [Fact]
    public void ReleaseCaches_DeserializeWithLastUpdatedAndEntries()
    {
        const string json = """
            {
              "LastUpdated": "2026-01-02T03:04:05Z",
              "Releases": [
                { "Version": "1.2.3", "DownloadUrl": "https://example.test/a.zip", "IsLatest": true,
                  "IsBeta": true, "IsNightly": false, "IsLatestStable": true, "IsLatestBeta": true,
                  "IsLatestNightly": false, "Variant": 1 }
              ]
            }
            """;

        AssertCache<OptiScalerReleasesCache>(json);
        AssertCache<ExtrasReleasesCache>(json);
        AssertCache<OptiPatcherReleasesCache>(json);
        AssertCache<XeFGUnlockReleasesCache>(json);
        AssertCache<HelixSRReleasesCache>(json);
        AssertCache<FakenvapiReleasesCache>(json);
        AssertCache<DlssEnablerMirrorReleasesCache>(json);
        AssertCache<StreamlineReleasesCache>(json);
    }

    [Theory]
    [InlineData(UpscalingQualityPreset.GameControlled, 1.5, 1.0)]
    [InlineData(UpscalingQualityPreset.NativeAa, 1.5, 1.0)]
    [InlineData(UpscalingQualityPreset.UltraQuality, 1.5, 1.3)]
    [InlineData(UpscalingQualityPreset.Quality, 1.5, 1.5)]
    [InlineData(UpscalingQualityPreset.Balanced, 1.5, 1.7)]
    [InlineData(UpscalingQualityPreset.Performance, 1.5, 2.0)]
    [InlineData(UpscalingQualityPreset.UltraPerformance, 1.5, 3.0)]
    [InlineData(UpscalingQualityPreset.Custom, 2.4, 2.4)]
    [InlineData(UpscalingQualityPreset.Custom, 9.0, 3.0)]
    [InlineData(UpscalingQualityPreset.Custom, 0.1, 1.0)]
    public void GameUpscalingQualitySettings_RatioCoversEveryPresetAndClampsCustom(
        UpscalingQualityPreset preset, double customRatio, double expected)
    {
        var settings = new GameUpscalingQualitySettings { Preset = preset, CustomRatio = customRatio };

        Assert.Equal(expected, settings.Ratio, 6);
    }

    [Fact]
    public void Game_ComputedThumbnailAndBadgeProperties()
    {
        var game = new Game();
        Assert.Null(game.ListThumbnailPath);
        game.CoverImageUrl = "https://example.test/cover.png";
        Assert.Equal(game.CoverImageUrl, game.ListThumbnailPath);
        game.IconImagePath = "/tmp/icon.png";
        Assert.Equal(game.IconImagePath, game.ListThumbnailPath);

        Assert.Equal("✦ OptiScaler", game.OptiscalerBadgeText);
        game.HelixSRVersion = "1.0.0";
        game.IsHelixSRInstalled = true;
        Assert.Equal("✦ OptiScaler HelixSR 1.0.0", game.OptiscalerBadgeText);
        game.IsHelixSRInstalled = false;
        game.OptiscalerVersion = " 2.0.0 ";
        Assert.Equal("✦ OptiScaler 2.0.0", game.OptiscalerBadgeText);
    }

    [Fact]
    public void AmdNrBridgeIniChange_ConstructorAndDefaultsRoundTrip()
    {
        var change = new AmdNrBridgeIniChange("Common", "Enable", "1", "0");
        Assert.Equal("Common", change.Section);
        Assert.Equal("Enable", change.Key);
        Assert.Equal("1", change.Value);
        Assert.Equal("0", change.Original);

        var restored = JsonSerializer.Deserialize<AmdNrBridgeIniChange>(JsonSerializer.Serialize(change));
        Assert.NotNull(restored);
        Assert.Equal("0", restored!.Original); // Original is preserved, not defaulted
        Assert.Equal("1", restored.Value);

        var empty = new AmdNrBridgeIniChange();
        Assert.Equal("", empty.Section);
        Assert.Equal("", empty.Key);
        Assert.Equal("", empty.Value);
        Assert.Null(empty.Original);
    }

    private static void AssertCache<TCache>(string json) where TCache : class
    {
        var cache = JsonSerializer.Deserialize<TCache>(json);
        Assert.NotNull(cache);
        Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc),
            (DateTime)typeof(TCache).GetProperty("LastUpdated")!.GetValue(cache)!);

        var entries = (IEnumerable)typeof(TCache).GetProperty("Releases")!.GetValue(cache)!;
        var entry = Assert.Single(entries.Cast<object>());
        Assert.Equal("1.2.3", (string)entry.GetType().GetProperty("Version")!.GetValue(entry)!);
        Assert.Equal("https://example.test/a.zip", (string)entry.GetType().GetProperty("DownloadUrl")!.GetValue(entry)!);
        var isLatest = entry.GetType().GetProperty("IsLatest")
            ?? entry.GetType().GetProperty("IsLatestStable"); // OptiScaler entries track channels separately
        Assert.NotNull(isLatest);
        Assert.True((bool)isLatest!.GetValue(entry)!);
    }
}
