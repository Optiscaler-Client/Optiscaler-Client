// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Services;
using OptiscalerClient.Services.Components;

namespace OptiscalerClient.Tests.Common;

/// <summary>
/// A <see cref="ComponentManagementService"/> backed by its own temporary AppData root. UI tests
/// that exercise settings windows must not read or write the developer's real config or share the
/// process-wide ConfigStore instance with other tests.
/// </summary>
internal sealed class IsolatedComponentService : IDisposable
{
    private readonly TempDirectoryFixture _fixture = new("ui-component");
    public string Root => _fixture.Root;
    public ComponentManagementService Service { get; }

    public IsolatedComponentService()
    {
        Service = new ComponentManagementService(new ComponentServiceDependencies
        {
            AppDataRoot = Root,
            RuntimeState = new AppRuntimeState(Root),
            ConfigPersistencePolicy = new ConfigPersistencePolicy(),
        });
    }

    public void Dispose() => _fixture.Dispose();
}
