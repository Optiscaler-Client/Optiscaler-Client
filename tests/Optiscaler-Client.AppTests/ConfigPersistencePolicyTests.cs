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
