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
using System.IO;

namespace OptiscalerClient.Services.Components;

/// <summary>Maps a Streamline SDK archive entry to the runtime DLL path used by OptiScaler.</summary>
public static class StreamlineArchiveHelper
{
    public static bool TryGetRuntimeRelativePath(string? archiveEntryPath, out string relativePath)
    {
        relativePath = string.Empty;
        if (string.IsNullOrWhiteSpace(archiveEntryPath))
            return false;

        const string marker = "bin/x64/";
        var normalized = archiveEntryPath.Replace('\\', '/').TrimStart('/');
        var markerIndex = normalized.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (markerIndex < 0)
            return false;

        var candidate = normalized[(markerIndex + marker.Length)..];
        if (string.IsNullOrWhiteSpace(candidate) ||
            !candidate.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            return false;

        relativePath = candidate.Replace('/', Path.DirectorySeparatorChar);
        return true;
    }
}
