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

using System.Threading;

namespace OptiscalerClient.Services;

/// <summary>
/// Controls whether configuration/UI-state persistence is currently allowed. Replaces the old
/// process-wide static <c>ConfigStore.PersistenceSuppressed</c> flag so a test can construct an
/// independent policy without affecting every other service instance in the process.
/// </summary>
public interface IConfigPersistencePolicy
{
    bool IsPersistenceSuppressed { get; }

    void SuppressPersistence();
}

/// <summary>Default policy: persistence is allowed until suppressed once (e.g. when clearing settings).</summary>
public sealed class ConfigPersistencePolicy : IConfigPersistencePolicy
{
    private int _suppressed;

    public bool IsPersistenceSuppressed => Volatile.Read(ref _suppressed) != 0;

    public void SuppressPersistence() => Interlocked.Exchange(ref _suppressed, 1);

    /// <summary>Restores persistence; intended for isolated tests that reuse a policy instance.</summary>
    public void ResumePersistence() => Interlocked.Exchange(ref _suppressed, 0);
}
