// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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
