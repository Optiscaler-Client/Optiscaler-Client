// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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
