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
using System.IO.Compression;
using System.Formats.Tar;
using System.Linq;
using OptiscalerClient.Helpers;

namespace OptiscalerClient.Services.DlssNr;

/// <summary>
/// Shared archive staging: validate every entry before touching an existing installation, then
/// extract into a staging folder and move it into place. Phase 0's containment guards stay here
/// (SafePath for tar entries/links, SafeArchivePath for zip entries); no downloader bypasses them.
/// </summary>
public static class ReleaseArchiveExtractor
{
    public static string ExtractTarGz(
        string archivePath, string destDir, string extractedFolderName, IDiagnosticSink log,
        string? stagingParent = null)
    {
        // Callers pass the game folder as the staging parent: GetDirectoryName(destDir) is null
        // when the game folder itself is a root path.
        var parent = stagingParent ?? Path.GetDirectoryName(destDir) ?? destDir;
        var stagingDir = Path.Combine(parent, $"{extractedFolderName}.staging-{Guid.NewGuid():N}");

        try
        {
            // Reject a bad archive before deleting the existing installation.
            using (var validateStream = File.OpenRead(archivePath))
            using (var validateGzip = new GZipStream(validateStream, CompressionMode.Decompress))
            using (var reader = new TarReader(validateGzip))
            {
                while (reader.GetNextEntry() is { } entry)
                {
                    if (!SafePath.TryResolveUnderRoot(stagingDir, entry.Name, out _))
                        throw new InvalidDataException($"[DlssNrLinuxWrapper] Tar entry '{entry.Name}' escapes the extraction directory.");

                    // A link entry can escape through its target even when its own name is fine.
                    // Match .NET's own resolution rules: a symlink target is relative to the link's
                    // directory, a hard link target to the extraction root. Containment must be
                    // checked against the extraction root in both cases — a relative link such as
                    // "bin/run -> ../lib/libx.so" stays inside the archive and is valid.
                    if (entry.EntryType is TarEntryType.SymbolicLink or TarEntryType.HardLink)
                    {
                        var linkBase = entry.EntryType == TarEntryType.SymbolicLink
                            ? Path.Combine(stagingDir, Path.GetDirectoryName(entry.Name) ?? string.Empty)
                            : stagingDir;
                        if (!SafePath.TryResolveUnderRoot(linkBase, entry.LinkName, out var linkTarget) ||
                            !SafePath.IsUnderRoot(stagingDir, linkTarget!))
                        {
                            throw new InvalidDataException($"[DlssNrLinuxWrapper] Tar link '{entry.Name}' points outside the extraction directory.");
                        }
                    }
                }
            }

            Directory.CreateDirectory(stagingDir);
            using (var fileStream = File.OpenRead(archivePath))
            using (var gzipStream = new GZipStream(fileStream, CompressionMode.Decompress))
                TarFile.ExtractToDirectory(gzipStream, stagingDir, overwriteFiles: true);

            // The tarball's own top-level entries are already named "dlssnr-linux-portable/..."
            // (see this project's context/dlssnr-on-amd-linux-setup.md), so extracting it INTO that
            // same folder name nests it one level deeper than intended — flatten it back out.
            var nested = Path.Combine(stagingDir, extractedFolderName);
            if (Directory.Exists(nested))
            {
                foreach (var entry in Directory.GetFileSystemEntries(nested))
                {
                    var name = Path.GetFileName(entry);
                    var target = Path.Combine(stagingDir, name);
                    if (Directory.Exists(entry)) Directory.Move(entry, target);
                    else File.Move(entry, target, overwrite: true);
                }
                Directory.Delete(nested, recursive: true);
            }

            if (Directory.Exists(destDir)) Directory.Delete(destDir, recursive: true);
            Directory.Move(stagingDir, destDir);

            log.Log($"[DlssNrLinuxWrapper] Extracted {archivePath} -> {destDir}");
            return destDir;
        }
        finally
        {
            if (Directory.Exists(stagingDir))
            {
                try { Directory.Delete(stagingDir, recursive: true); } catch { }
            }
        }
    }

    /// <summary>Extracts a release zip flat into <paramref name="destDir"/>, dropping its single
    /// top-level folder ("AMD-NR-bridge\"). The zip is written with backslash separators, which
    /// ZipFile.ExtractToDirectory on Linux would turn into literal file names — so entries are
    /// normalized by hand and validated by the shared SafeArchivePath guard (its old local
    /// OrdinalIgnoreCase StartsWith check accepted case-variant siblings on Linux).</summary>
    public static void ExtractZip(string zipPath, string destDir)
    {
        Directory.CreateDirectory(destDir);

        using var archive = ZipFile.OpenRead(zipPath);
        var entries = archive.Entries
            .Select(e => (Entry: e, Key: e.FullName.Replace('\\', '/').TrimStart('/')))
            .Where(e => e.Key.Length > 0 && !e.Key.EndsWith('/'))
            .ToList();

        if (entries.Count > 100_000)
            throw new InvalidDataException("Archive contains too many entries.");

        var firstSegments = entries.Select(e => e.Key.Split('/')[0]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var stripPrefix = firstSegments.Count == 1 && entries.All(e => e.Key.Contains('/')) ? firstSegments[0] + "/" : "";

        long totalBytes = 0;
        foreach (var (entry, key) in entries)
        {
            if (SafeArchivePath.IsZipSymlink(entry.ExternalAttributes))
                throw new InvalidDataException($"Zip symlink entry '{entry.FullName}' is not allowed.");
            var destPath = SafeArchivePath.ResolveWithCommonPrefix(destDir, key, stripPrefix);
            SafeArchivePath.EnsureNoLinkSegments(destDir, destPath);
            Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
            using var entryStream = entry.Open();
            using var fileStream = File.Create(destPath);
            var buffer = new byte[81920];
            int read;
            while ((read = entryStream.Read(buffer, 0, buffer.Length)) > 0)
            {
                totalBytes += read;
                if (totalBytes > 4L * 1024 * 1024 * 1024)
                    throw new InvalidDataException("Archive exceeds the maximum extracted size.");
                fileStream.Write(buffer, 0, read);
            }
        }
    }
}
