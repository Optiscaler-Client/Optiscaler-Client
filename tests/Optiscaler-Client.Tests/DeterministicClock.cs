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

namespace OptiscalerClient.Tests;

/// <summary>
/// Test-side clock seam. Production code reads DateTime directly; this does not replace those
/// reads, but it gives every timestamp a test writes (file stamps, cache entries) one explicit,
/// frozen value so staleness logic no longer depends on the machine's wall clock.
/// Also linked into the AppTests project.
/// </summary>
internal sealed class DeterministicClock : OptiscalerClient.Services.IClock
{
    public DateTime UtcNow { get; }
    public DateTime Now => UtcNow.ToLocalTime();

    public DeterministicClock(DateTime utcNow) => UtcNow = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);

    public static DeterministicClock Frozen() => new(new DateTime(2026, 9, 10, 12, 0, 0, DateTimeKind.Utc));

    public DateTime Offset(TimeSpan delta) => UtcNow + delta;
}
