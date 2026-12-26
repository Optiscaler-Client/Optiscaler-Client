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
    // Zip-bomb / resource-exhaustion bounds shared by every extraction path.
    internal const int MaxEntries = 100_000;
    internal const long MaxTotalBytes = 4L * 1024 * 1024 * 1024;

    private sealed class ExtractionBudget
    {
        public int Entries;
        public long Bytes;

        public void CountEntry()
        {
            if (++Entries > MaxEntries)
                throw new InvalidDataException($"Archive contains more than {MaxEntries} entries.");
        }

        public void AddBytes(long count)
        {
            Bytes += count;
            if (Bytes > MaxTotalBytes)
                throw new InvalidDataException("Archive exceeds the maximum extracted size.");
        }
    }

    public int ExtractAll(string archivePath, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        var count = 0;
        var budget = new ExtractionBudget();
        using var archive = ArchiveFactory.OpenArchive(archivePath);
        foreach (var entry in archive.Entries.Where(e => !e.IsDirectory))
        {
            if (!string.IsNullOrEmpty(entry.LinkTarget))
                throw new InvalidDataException($"Archive link entry '{entry.Key}' is not allowed.");
            budget.CountEntry();
            WriteEntry(entry.Key ?? string.Empty, destinationDir, entry.OpenEntryStream, budget);
            count++;
        }
        return count;
    }

    public int ExtractMatching(string archivePath, string destinationDir, Func<string, string?> relativePath)
    {
        Directory.CreateDirectory(destinationDir);
        var count = 0;
        var budget = new ExtractionBudget();
        using var archive = ArchiveFactory.OpenArchive(archivePath);
        foreach (var entry in archive.Entries.Where(e => !e.IsDirectory))
        {
            var relative = relativePath(entry.Key ?? string.Empty);
            if (relative == null) continue;
            if (!string.IsNullOrEmpty(entry.LinkTarget))
                throw new InvalidDataException($"Archive link entry '{entry.Key}' is not allowed.");
            budget.CountEntry();
            WriteEntry(relative, destinationDir, entry.OpenEntryStream, budget);
            count++;
        }
        return count;
    }

    public int ExtractZipSafely(string zipPath, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        var count = 0;
        var budget = new ExtractionBudget();
        using var archive = ZipFile.OpenRead(zipPath);
        foreach (var entry in archive.Entries)
        {
            if (string.IsNullOrEmpty(entry.Name)) continue; // directory marker
            if (SafeArchivePath.IsZipSymlink(entry.ExternalAttributes))
                throw new InvalidDataException($"Zip symlink entry '{entry.FullName}' is not allowed.");
            budget.CountEntry();
            var destPath = SafeArchivePath.Resolve(destinationDir, entry.FullName);
            SafeArchivePath.EnsureNoLinkSegments(destinationDir, destPath);
            var parent = Path.GetDirectoryName(destPath);
            if (parent != null && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
            using var entryStream = entry.Open();
            using var fileStream = File.Create(destPath);
            CopyBounded(entryStream, fileStream, budget);
            count++;
        }
        return count;
    }

    public int ExtractWithCommonPrefix(string archivePath, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        var count = 0;
        var budget = new ExtractionBudget();
        using var stream = File.OpenRead(archivePath);
        using var archive = ArchiveFactory.OpenArchive(stream);
        var fileEntries = archive.Entries.Where(e => !e.IsDirectory).ToList();
        var commonPrefix = FindCommonArchivePrefix(fileEntries.Select(e => e.Key).ToList());
        foreach (var entry in fileEntries)
        {
            if (!string.IsNullOrEmpty(entry.LinkTarget))
                throw new InvalidDataException($"Archive link entry '{entry.Key}' is not allowed.");
            budget.CountEntry();
            using var entryStream = entry.OpenEntryStream();
            var destPath = SafeArchivePath.ResolveWithCommonPrefix(
                destinationDir, entry.Key ?? string.Empty, commonPrefix);
            SafeArchivePath.EnsureNoLinkSegments(destinationDir, destPath);
            var destDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(destDir)) Directory.CreateDirectory(destDir);
            using var fileStream = File.Create(destPath);
            CopyBounded(entryStream, fileStream, budget);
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

    private static void WriteEntry(string key, string destinationDir, Func<Stream> openEntryStream, ExtractionBudget budget)
    {
        var destPath = SafeArchivePath.Resolve(destinationDir, key);
        SafeArchivePath.EnsureNoLinkSegments(destinationDir, destPath);
        var destDir = Path.GetDirectoryName(destPath);
        if (!string.IsNullOrEmpty(destDir)) Directory.CreateDirectory(destDir);
        using var entryStream = openEntryStream();
        using var fileStream = File.Create(destPath);
        CopyBounded(entryStream, fileStream, budget);
    }

    private static void CopyBounded(Stream input, Stream output, ExtractionBudget budget)
    {
        var buffer = new byte[81920];
        int read;
        while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            budget.AddBytes(read);
            output.Write(buffer, 0, read);
        }
    }
}
