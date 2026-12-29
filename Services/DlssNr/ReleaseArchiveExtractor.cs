// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.IO.Compression;
using System.Formats.Tar;
using OptiscalerClient.Helpers;
using OptiscalerClient.Services.Components;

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
    /// top-level folder ("AMD-NR-bridge\"). Validation/bounds/copying live in the shared
    /// <see cref="SafeArchiveExtractor.ExtractFlatZip"/> path (SafeArchivePath guard, symlink
    /// rejection, entry/size limits and backslash normalization).</summary>
    public static void ExtractZip(string zipPath, string destDir)
        => SafeArchiveExtractor.ExtractFlatZip(zipPath, destDir);
}
