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

namespace OptiscalerClient.Services.Components;

/// <summary>
/// The single archive-extraction seam. Every entry is resolved through SafeArchivePath, so a
/// malicious archive cannot write outside its destination folder regardless of component.
/// </summary>
public interface ISafeArchiveExtractor
{
    /// <summary>Extracts every file entry, preserving its archive-relative path.</summary>
    int ExtractAll(string archivePath, string destinationDir);

    /// <summary>Extracts only entries whose key maps to a relative path; null skips an entry.</summary>
    int ExtractMatching(string archivePath, string destinationDir, Func<string, string?> relativePath);

    /// <summary>Extracts a plain zip, preserving the original ZipFile-based behaviour.</summary>
    int ExtractZipSafely(string zipPath, string destinationDir);

    /// <summary>Extracts file entries after stripping a common top-level folder.</summary>
    int ExtractWithCommonPrefix(string archivePath, string destinationDir);

    /// <summary>Finds the shared top-level folder of a set of archive keys.</summary>
    string FindCommonArchivePrefix(IReadOnlyList<string?> keys);
}
