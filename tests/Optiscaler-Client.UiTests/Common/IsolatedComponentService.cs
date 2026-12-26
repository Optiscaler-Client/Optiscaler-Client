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
    public string Root { get; }
    public ComponentManagementService Service { get; }

    public IsolatedComponentService()
    {
        Root = Path.Combine(Path.GetTempPath(), $"OptiscalerClientUiTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(Root);
        Service = new ComponentManagementService(new ComponentServiceDependencies
        {
            AppDataRoot = Root,
            RuntimeState = new AppRuntimeState(Root),
            ConfigPersistencePolicy = new ConfigPersistencePolicy(),
        });

    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(Root))
                Directory.Delete(Root, recursive: true);
        }
        catch
        {
            // Best-effort temp cleanup; a failed delete must not fail the test.
        }
    }
}
