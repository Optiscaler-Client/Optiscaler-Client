// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Models;

namespace OptiscalerClient.Services;

/// <summary>
/// The single loader/saver for app configuration. AppData config takes priority over the shipped
/// template, which in turn only fills in repository endpoints and exclusions that the user has
/// never overridden. Implementations keep every legacy JSON key intact.
/// </summary>
public interface IConfigStore
{
    /// <summary>Absolute path of the persisted AppData config.json.</summary>
    string ConfigFilePath { get; }

    /// <summary>Loads (and caches) the process-wide configuration instance.</summary>
    AppConfiguration Load();

    /// <summary>Persists the full configuration, including mirrored UI state keys.</summary>
    void Save(AppConfiguration config);

    /// <summary>
    /// Loads only the scan exclusion list, falling back to <see cref="ScanExclusionDefaults"/>
    /// when the file is missing/malformed or the property is absent.
    /// </summary>
    IReadOnlyList<ScanExclusion> LoadExclusions();
}
