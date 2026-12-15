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
            if (normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                normalized = normalized[prefix.Length..];
        }

        if (string.IsNullOrEmpty(normalized))
            throw new InvalidOperationException("Archive entry has an empty path.");

        return Resolve(destinationDir, normalized);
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
