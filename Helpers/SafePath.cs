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

namespace OptiscalerClient.Helpers;

/// <summary>
/// Guards paths that come from user-editable manifests or remote metadata. Every relative path
/// is resolved against an explicit root and rejected if it is rooted or escapes that root
/// (e.g. "..\..\evil.dll", "/etc/passwd", "C:\Windows\..." on Windows). The containment rules
/// live in <see cref="PathContainment"/> and are shared with <see cref="SafeArchivePath"/>.
/// </summary>
public static class SafePath
{
    /// <summary>Resolves <paramref name="relativePath"/> under <paramref name="root"/> and throws
    /// <see cref="ArgumentException"/> if it would point at or outside the root.</summary>
    public static string ResolveUnderRoot(string root, string relativePath, string paramName = "relativePath") =>
        PathContainment.ResolveUnderRoot(root, relativePath, paramName: paramName);

    /// <summary>Non-throwing variant for callers that only need to skip bad entries.</summary>
    public static bool TryResolveUnderRoot(string root, string relativePath, out string? resolved)
    {
        try
        {
            resolved = ResolveUnderRoot(root, relativePath);
            return true;
        }
        catch (ArgumentException)
        {
            resolved = null;
            return false;
        }
    }

    /// <summary>Returns true when <paramref name="fullPath"/> is <paramref name="root"/> itself or
    /// is contained by it, using the platform's path comparison rules.</summary>
    public static bool IsUnderRoot(string root, string fullPath) =>
        PathContainment.IsUnderRoot(root, fullPath);

    /// <summary>
    /// Pure (filesystem-free) check used for paths read from installation manifests: rooted paths,
    /// <c>..</c> segments and platform-specific traversal are all rejected even when the manifest
    /// was produced on a different OS (Windows-style <c>..\</c> on Linux is rejected too).
    /// </summary>
    public static bool IsSafeRelativePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            return false;
        if (relativePath.Contains("../", StringComparison.Ordinal) ||
            relativePath.Contains("..\\", StringComparison.Ordinal))
            return false;

        return TryResolveUnderRoot(
            Path.Combine(Path.GetTempPath(), "optic-relative-path-probe"), relativePath, out _);
    }

    /// <summary>
    /// Turns untrusted remote metadata (release tags, cache keys, asset names) into a single safe
    /// path segment. Kept here as a thin delegate because callers throughout the app already use
    /// this name; the implementation is shared with archive path handling.
    /// </summary>
    public static string SanitizeSegment(string value) => PathContainment.SanitizeSegment(value);

    /// <summary>
    /// Like <see cref="TryResolveUnderRoot"/>, but also rejects a path that crosses a symbolic link
    /// below the root. Backup/restore targets can be planted as links by another mod; a lexical
    /// check alone would happily copy an original game file over the link's target outside the
    /// game directory (or import an arbitrary file from outside the backup store).
    /// The root itself is trusted (a Steam library may legitimately be a link).
    /// </summary>
    public static bool TryResolveUnderRootWithoutLinks(
        string root, string relativePath, out string? resolved)
    {
        if (!TryResolveUnderRoot(root, relativePath, out resolved) || resolved == null)
            return false;

        var rootFull = PathContainment.GetFullRoot(root);
        var relative = Path.GetRelativePath(rootFull, resolved);
        if (relative == ".")
            return true;

        var current = rootFull;
        foreach (var segment in relative.Split(Path.DirectorySeparatorChar,
                     Path.AltDirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            try
            {
                // LinkTarget also reports dangling links, which File.Exists/Directory.Exists do not.
                if (new FileInfo(current).LinkTarget != null)
                {
                    resolved = null;
                    return false;
                }
            }
            catch
            {
                resolved = null;
                return false;
            }
        }

        return true;
    }
}
