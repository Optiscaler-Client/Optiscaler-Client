// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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
