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
/// Single guard for every archive entry extracted into a cache/game directory (zip-slip
/// prevention). Kept BCL-only so it can be unit tested without Avalonia or the download stack.
/// Archive entries use <see cref="PathContainment"/>'s shared rules; unlike SafePath's manifest
/// paths they must resolve strictly below the destination (an entry naming the folder itself is
/// rejected).
/// </summary>
public static class SafeArchivePath
{
    public static string Resolve(string destinationDir, string entryPath)
    {
        var normalized = Normalize(entryPath);

        if (Path.IsPathRooted(normalized) || !string.IsNullOrEmpty(Path.GetPathRoot(normalized)))
            throw new InvalidOperationException($"Archive entry '{entryPath}' is an absolute path.");

        try
        {
            return PathContainment.ResolveUnderRoot(
                destinationDir, normalized, allowRoot: false, paramName: "entryPath");
        }
        catch (ArgumentException)
        {
            throw new InvalidOperationException(
                $"Archive entry '{entryPath}' would extract outside destination directory.");
        }
    }

    /// <summary>
    /// Same guard as <see cref="Resolve"/> for archives whose files live under a common top-level
    /// folder: the prefix is stripped first, then the remaining entry is validated as a relative
    /// path inside <paramref name="destinationDir"/>. Custom-version imports previously did this
    /// with an unconditional OrdinalIgnoreCase containment check, which on Linux accepted a
    /// case-variant sibling directory ("../OPTISCALER/...") as being inside the cache folder.
    /// </summary>
    public static string ResolveWithCommonPrefix(
        string destinationDir, string entryPath, string commonPrefix)
    {
        var normalized = Normalize(entryPath);
        if (!string.IsNullOrEmpty(commonPrefix))
        {
            var prefix = Normalize(commonPrefix);
            var separator = Path.DirectorySeparatorChar;
            // Require a segment boundary after the prefix ("OptiScaler" must not strip
            // "OptiScalerEvil/..."), and compare with the platform's casing rules.
            if (!prefix.EndsWith(separator) && !prefix.EndsWith(Path.AltDirectorySeparatorChar))
                prefix += separator;
            if (normalized.StartsWith(prefix, PathContainment.Comparison))
                normalized = normalized[prefix.Length..];
        }

        if (string.IsNullOrEmpty(normalized))
            throw new InvalidOperationException("Archive entry has an empty path.");

        return Resolve(destinationDir, normalized);
    }

    /// <summary>
    /// Rejects a destination whose existing path segments contain a symlink/reparse point under
    /// <paramref name="destinationDir"/>. Archive entries can otherwise be redirected through a
    /// pre-existing link even when their lexical path is inside the destination.
    /// </summary>
    public static void EnsureNoLinkSegments(string destinationDir, string fullPath)
    {
        var root = PathContainment.GetFullRoot(destinationDir);
        var relative = Path.GetRelativePath(root, fullPath);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
            throw new InvalidOperationException("Extraction target escapes the destination directory.");

        var current = root;
        foreach (var segment in relative.Split(
                     new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                     StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, segment);
            // LinkTarget is read from the link itself, so it also detects a dangling symlink
            // (whose Exists property is false). Any lookup failure fails closed.
            string? linkTarget;
            try
            {
                linkTarget = new FileInfo(current).LinkTarget ?? new DirectoryInfo(current).LinkTarget;
                if (linkTarget == null && (File.Exists(current) || Directory.Exists(current)) &&
                    (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    linkTarget = "(reparse point)";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new InvalidOperationException(
                    $"Could not verify extraction path '{relative}' for links.", ex);
            }
            if (linkTarget != null)
                throw new InvalidOperationException(
                    $"Extraction target '{relative}' traverses a symbolic link.");
        }
    }

    /// <summary>True when a zip entry's Unix mode marks it as a symbolic link.</summary>
    public static bool IsZipSymlink(int externalAttributes)
    {
        var unixMode = (externalAttributes >> 16) & 0xFFFF;
        return (unixMode & 0xF000) == 0xA000;
    }

    private static string Normalize(string entryPath)
    {
        if (string.IsNullOrWhiteSpace(entryPath))
            throw new InvalidOperationException("Archive entry has an empty path.");

        // Archives built on Windows use '\' separators. Normalize them so a Windows-style
        // traversal entry can't become a literal (but still unwanted) '..\evil.dll' file on Linux.
        return OperatingSystem.IsWindows()
            ? entryPath.Replace('/', '\\')
            : entryPath.Replace('\\', '/');
    }
}
