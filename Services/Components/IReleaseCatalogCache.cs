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

using System;
using System.Collections.Generic;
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
