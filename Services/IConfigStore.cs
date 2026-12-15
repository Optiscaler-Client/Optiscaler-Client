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

using System.Collections.Generic;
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
