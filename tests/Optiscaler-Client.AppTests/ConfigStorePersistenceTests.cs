// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests;

public sealed class ConfigStorePersistenceTests
{
    [Fact]
    public void FreshConfiguration_WithNaNWindowPosition_RoundTripsThroughGeneratedContext()
    {
        var config = new AppConfiguration();
        Assert.True(double.IsNaN(config.WindowLeft));
        Assert.True(double.IsNaN(config.WindowTop));

        var json = JsonSerializer.Serialize(config, OptimizerContext.Default.AppConfiguration);
        var roundTripped = JsonSerializer.Deserialize(json, OptimizerContext.Default.AppConfiguration);

        Assert.NotNull(roundTripped);
        Assert.True(double.IsNaN(roundTripped!.WindowLeft));
        Assert.True(double.IsNaN(roundTripped.WindowTop));
    }

    [Fact]
    public void Save_FreshConfigurationWithNaNWindowPosition_PersistsBothFiles()
    {
        using var fixture = new TempDirectoryFixture("config-persistence");
        var root = fixture.Root;
        var configPath = Path.Combine(root, "config.json");
        var statePath = Path.Combine(root, "ui-state.json");
        var store = new ConfigStore(configPath, new UiStateStore(statePath));

        var config = store.Load();
        Assert.True(double.IsNaN(config.WindowLeft));
        config.Language = "tr";
        store.Save(config);

        Assert.True(File.Exists(configPath));
        Assert.True(File.Exists(statePath));

        var saved = JsonDocument.Parse(File.ReadAllText(configPath)).RootElement;
        Assert.Equal("tr", saved.GetProperty("Language").GetString());

        var state = JsonSerializer.Deserialize(
            File.ReadAllText(statePath), UiStateJsonContext.Default.UiState);
        Assert.NotNull(state);
        Assert.True(double.IsNaN(state!.WindowLeft));
    }
}
