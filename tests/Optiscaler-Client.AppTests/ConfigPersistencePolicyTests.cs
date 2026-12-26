// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.IO;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests;

public sealed class ConfigPersistencePolicyTests
{
    [Fact]
    public void SuppressedPolicyPreventsSaveWithoutChangingGlobalPolicy()
    {
        using var fixture = new TempDirectoryFixture("config-policy");
        var configPath = Path.Combine(fixture.Root, "config.json");
        var statePath = Path.Combine(fixture.Root, "ui-state.json");
        var runtime = new AppRuntimeState(fixture.Root);
        var uiStateStore = new UiStateStore(statePath);

        var activeStore = new ConfigStore(
            configPath,
            uiStateStore,
            persistencePolicy: new ConfigPersistencePolicy(),
            runtimeState: runtime);
        activeStore.Save(new AppConfiguration { Language = "en" });
        Assert.True(File.Exists(configPath));
        var originalConfig = File.ReadAllText(configPath);
        var originalState = File.ReadAllText(statePath);

        var policy = new ConfigPersistencePolicy();
        policy.SuppressPersistence();
        Assert.True(policy.IsPersistenceSuppressed);
        Assert.False(AppServices.ConfigPersistence.IsPersistenceSuppressed);

        var suppressedStore = new ConfigStore(
            configPath,
            uiStateStore,
            persistencePolicy: policy,
            runtimeState: runtime);
        suppressedStore.Save(new AppConfiguration { Language = "tr" });

        Assert.Equal(originalConfig, File.ReadAllText(configPath));
        Assert.Equal(originalState, File.ReadAllText(statePath));
        Assert.False(AppServices.ConfigPersistence.IsPersistenceSuppressed);
    }

    [Fact]
    public void PolicyInstancesAreIndependentAndCanResume()
    {
        var first = new ConfigPersistencePolicy();
        var second = new ConfigPersistencePolicy();

        first.SuppressPersistence();
        Assert.True(first.IsPersistenceSuppressed);
        Assert.False(second.IsPersistenceSuppressed);

        first.ResumePersistence();
        Assert.False(first.IsPersistenceSuppressed);
    }
}
