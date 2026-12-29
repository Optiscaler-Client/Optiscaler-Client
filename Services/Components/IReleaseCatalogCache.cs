// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Models;

namespace OptiscalerClient.Services.Components;

/// <summary>
/// One component's persistent release metadata: load it, merge a fresh listing without ever
/// dropping old versions, and expose the entries/latest tag used by the version pickers.
/// </summary>
public interface IReleaseCatalogCache<T> where T : ReleaseEntry
{
    IReadOnlyList<T> Releases { get; }
    DateTime LastUpdated { get; }
    T? Find(string version);
    void Load();
    void Save();
    void Merge(IEnumerable<T> fetched);
}
