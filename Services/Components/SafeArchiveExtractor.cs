// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.IO.Compression;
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
            ExtractZipEntry(entry, entry.FullName, destinationDir, commonPrefix: null, budget: budget);
            count++;
        }
        return count;
    }

    /// <summary>Extracts a release zip flat, dropping its single top-level folder after
    /// normalizing Windows separators; shares validation/bounds/copying with ExtractZipSafely.</summary>
    internal static void ExtractFlatZip(string zipPath, string destinationDir)
    {
        Directory.CreateDirectory(destinationDir);
        using var archive = ZipFile.OpenRead(zipPath);
        var entries = archive.Entries
            .Select(e => (Entry: e, Key: e.FullName.Replace('\\', '/').TrimStart('/')))
            .Where(e => e.Key.Length > 0 && !e.Key.EndsWith('/'))
            .ToList();

        if (entries.Count > MaxEntries)
            throw new InvalidDataException("Archive contains too many entries.");

        var firstSegments = entries.Select(e => e.Key.Split('/')[0])
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var stripPrefix = firstSegments.Count == 1 && entries.All(e => e.Key.Contains('/'))
            ? firstSegments[0] + "/"
            : "";

        var budget = new ExtractionBudget();
        foreach (var (entry, key) in entries)
            ExtractZipEntry(entry, key, destinationDir, stripPrefix, budget);
    }

    private static void ExtractZipEntry(
        ZipArchiveEntry entry, string key, string destinationDir, string? commonPrefix, ExtractionBudget budget)
    {
        if (SafeArchivePath.IsZipSymlink(entry.ExternalAttributes))
            throw new InvalidDataException($"Zip symlink entry '{entry.FullName}' is not allowed.");
        budget.CountEntry();
        var destPath = commonPrefix == null
            ? SafeArchivePath.Resolve(destinationDir, key)
            : SafeArchivePath.ResolveWithCommonPrefix(destinationDir, key, commonPrefix);
        SafeArchivePath.EnsureNoLinkSegments(destinationDir, destPath);
        var parent = Path.GetDirectoryName(destPath);
        if (parent != null && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
        using var entryStream = entry.Open();
        using var fileStream = File.Create(destPath);
        CopyBounded(entryStream, fileStream, budget);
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
