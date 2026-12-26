// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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
