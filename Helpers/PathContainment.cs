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
using System.Text;

namespace OptiscalerClient.Helpers;

/// <summary>
/// The single path-containment policy shared by <see cref="SafePath"/> (filesystem paths from
/// manifests) and <see cref="SafeArchivePath"/> (archive entry names). Both normalize with
/// <see cref="Path.GetFullPath"/>, keep the filesystem root's trailing separator, and compare
/// with the platform's rules (case-insensitive on Windows, case-sensitive elsewhere).
///
/// This is deliberately a lexical guard: it does not follow or reject symbolic links. Callers
/// that need link rejection (backup/restore) use SafePath.TryResolveUnderRootWithoutLinks; link
/// handling for the Agility SDK casing alias belongs to the installer, not to this primitive.
/// </summary>
public static class PathContainment
{
    /// <summary>Platform path comparison: NTFS is case-insensitive, other filesystems are not.</summary>
    public static StringComparison Comparison => OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    /// <summary>
    /// Full, normalized root without a trailing separator (except on a filesystem/drive root,
    /// where Path itself keeps it). TrimEnd would turn "C:\" into the drive-relative "C:" and
    /// "/" into an empty string, both of which would resolve against the wrong base.
    /// </summary>
    public static string GetFullRoot(string root) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));

    /// <summary>Prefix a normalized full root needs to contain a child path.</summary>
    public static string GetContainmentPrefix(string rootFull) =>
        rootFull.EndsWith(Path.DirectorySeparatorChar) ||
        rootFull.EndsWith(Path.AltDirectorySeparatorChar)
            ? rootFull
            : rootFull + Path.DirectorySeparatorChar;

    /// <summary>
    /// True when <paramref name="fullPath"/> is <paramref name="root"/> itself (unless
    /// <paramref name="allowRoot"/> is false) or is contained by it.
    /// </summary>
    public static bool IsUnderRoot(string root, string fullPath, bool allowRoot = true)
    {
        var rootFull = GetFullRoot(root);
        var pathFull = Path.GetFullPath(fullPath);

        if (pathFull.Equals(rootFull, Comparison))
            return allowRoot;

        return pathFull.StartsWith(GetContainmentPrefix(rootFull), Comparison);
    }

    /// <summary>
    /// Resolves a relative path under <paramref name="root"/>, rejecting rooted inputs,
    /// drive-relative inputs and anything that escapes the root. Archive callers pass
    /// <paramref name="allowRoot"/>: false so an entry naming the destination folder itself is
    /// rejected too.
    /// </summary>
    public static string ResolveUnderRoot(
        string root, string relativePath, bool allowRoot = true, string paramName = "relativePath")
    {
        if (string.IsNullOrWhiteSpace(relativePath))
            throw new ArgumentException("A non-empty relative path is required.", paramName);
        if (Path.IsPathRooted(relativePath) || !string.IsNullOrEmpty(Path.GetPathRoot(relativePath)))
            throw new ArgumentException("A non-rooted relative path is required.", paramName);

        var rootFull = GetFullRoot(root);
        var resolved = Path.GetFullPath(Path.Combine(rootFull, relativePath));

        if (resolved.Equals(rootFull, Comparison))
        {
            if (allowRoot) return resolved;
            throw new ArgumentException("The path resolves to the root directory.", paramName);
        }

        if (!resolved.StartsWith(GetContainmentPrefix(rootFull), Comparison))
            throw new ArgumentException("The path escapes the root directory.", paramName);

        return resolved;
    }

    /// <summary>
    /// Turns untrusted remote metadata (release tags, cache keys, asset names) into a single safe
    /// path segment. Both separators are replaced so "release/../evil" can never become a parent
    /// directory reference, and "." / ".." / blank values collapse to "unknown".
    /// </summary>
    public static string SanitizeSegment(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "unknown";

        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(value.Length);
        foreach (var c in value)
            sb.Append(c == '/' || c == '\\' || Array.IndexOf(invalid, c) >= 0 ? '_' : c);

        var sanitized = sb.ToString();
        return sanitized is "." or ".." ? "unknown" : sanitized;
    }
}
