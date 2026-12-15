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
using System.IO;
using System.IO.Compression;
using System.Linq;
using OptiscalerClient.Helpers;
using SharpCompress.Archives;

namespace OptiscalerClient.Services.Components;

/// <summary>
/// Every archive entry is resolved with SafeArchivePath before a file is created. A traversal
/// entry therefore throws before any byte outside the destination can be written.
/// </summary>
public sealed class SafeArchiveExtractor : ISafeArchiveExtractor
{
    public int ExtractAll(string archivePath, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        var count = 0;
        using var archive = ArchiveFactory.OpenArchive(archivePath);
        foreach (var entry in archive.Entries.Where(e => !e.IsDirectory))
        {
            WriteEntry(entry.Key ?? string.Empty, destinationDir, entry.OpenEntryStream);
            count++;
        }
        return count;
    }

    public int ExtractMatching(string archivePath, string destinationDir, Func<string, string?> relativePath)
    {
        Directory.CreateDirectory(destinationDir);
        var count = 0;
        using var archive = ArchiveFactory.OpenArchive(archivePath);
        foreach (var entry in archive.Entries.Where(e => !e.IsDirectory))
        {
            var relative = relativePath(entry.Key ?? string.Empty);
            if (relative == null) continue;
            WriteEntry(relative, destinationDir, entry.OpenEntryStream);
            count++;
        }
        return count;
    }

    public int ExtractZipSafely(string zipPath, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        var count = 0;
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue; // directory marker
            var destPath = SafeArchivePath.Resolve(destinationDir, entry.FullName);
            var parent = Path.GetDirectoryName(destPath);
            if (parent != null && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
            entry.ExtractToFile(destPath, overwrite: true);
            count++;
        }
        return count;
    }

    public int ExtractWithCommonPrefix(string archivePath, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        var count = 0;
        using var stream = File.OpenRead(archivePath);
        using var archive = ArchiveFactory.OpenArchive(stream);
        var fileEntries = archive.Entries.Where(e => !e.IsDirectory).ToList();
        var commonPrefix = FindCommonArchivePrefix(fileEntries.Select(e => e.Key).ToList());
        foreach (var entry in fileEntries)
        {
            using var entryStream = entry.OpenEntryStream();
            var destPath = SafeArchivePath.ResolveWithCommonPrefix(
                destinationDir, entry.Key ?? string.Empty, commonPrefix);
            var destDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(destDir)) Directory.CreateDirectory(destDir);
            using var fileStream = File.Create(destPath);
            entryStream.CopyTo(fileStream, 81920);
            count++;
        }
        return count;
    }

    public string FindCommonArchivePrefix(IReadOnlyList<string?> keys)
    {
        if (keys.Count == 0) return "";
        var normalizedKeys = keys.Select(k => (k ?? "").Replace('/', Path.DirectorySeparatorChar)).ToList();
        var firstSep = normalizedKeys[0].IndexOf(Path.DirectorySeparatorChar);
        if (firstSep < 0) return "";
        var candidate = normalizedKeys[0].Substring(0, firstSep + 1);
        if (normalizedKeys.All(k => k.StartsWith(candidate, StringComparison.OrdinalIgnoreCase)))
            return candidate;
        return "";
    }

    private static void WriteEntry(string key, string destinationDir, Func<Stream> openEntryStream)
    {
        var destPath = SafeArchivePath.Resolve(destinationDir, key);
        var destDir = Path.GetDirectoryName(destPath);
        if (!string.IsNullOrEmpty(destDir)) Directory.CreateDirectory(destDir);
        using var entryStream = openEntryStream();
        using var fileStream = File.Create(destPath);
        entryStream.CopyTo(fileStream, 81920);
    }
}
