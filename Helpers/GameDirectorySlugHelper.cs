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
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Computes a deterministic, filesystem-safe identifier for a game directory.
/// Kept separate from BackupStoreService so the path-normalization rules can be tested
/// without the filesystem store, Avalonia or the installation manifest types.
/// </summary>
public static class GameDirectorySlugHelper
{
    /// <summary>
    /// Format: {readable_suffix}_{8-char-hash}
    /// Example: "bin_x64_3f7a2c1d"
    /// </summary>
    public static string ComputeGameSlug(string gameDir)
    {
        if (string.IsNullOrWhiteSpace(gameDir))
            return "unknown_00000000";

        string normalized;
        bool isWindowsDrivePath = Regex.IsMatch(gameDir, @"^[a-zA-Z]:[/\\]");

        if (OperatingSystem.IsWindows() || !isWindowsDrivePath)
        {
            try
            {
                normalized = Path.GetFullPath(gameDir);
            }
            catch
            {
                normalized = gameDir;
            }
        }
        else
        {
            normalized = gameDir;
        }

        // "/" is the filesystem root on Unix, but the current drive's root on Windows (e.g.
        // "D:\"), which would otherwise produce a readable suffix like "d_" instead of the
        // generic one. Treat every platform's root as the same edge case.
        var isRootPath = IsRootPath(normalized);

        normalized = normalized
            .Replace('\\', '/')
            .TrimEnd('/')
            .ToLowerInvariant();

        // 8-char hex hash for uniqueness
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        var hash = Convert.ToHexString(hashBytes)[..8].ToLowerInvariant();

        // Human-readable suffix: last 2 path segments, sanitized
        var parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);

        var readable = string.Join("_", parts.TakeLast(2)
            .Select(p => Regex.Replace(p, @"[^\w\-]", "_")));

        if (isRootPath || string.IsNullOrEmpty(readable))
            readable = "game";

        return $"{readable}_{hash}";
    }

    private static bool IsRootPath(string path)
    {
        try
        {
            var root = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root)) return false;
            return path.TrimEnd('\\', '/').Equals(root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            // Malformed input (e.g. an embedded NUL) is handled by the normal fallback below.
            return false;
        }
    }
}
