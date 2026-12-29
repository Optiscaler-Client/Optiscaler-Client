// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Services.Components;

/// <summary>
/// The single archive-extraction seam. Every entry is resolved through SafeArchivePath, so a
/// malicious archive cannot write outside its destination folder regardless of component.
/// </summary>
public interface ISafeArchiveExtractor
{
    /// <summary>Extracts every file entry, preserving its archive-relative path.</summary>
    int ExtractAll(string archivePath, string destinationDir);

    /// <summary>Extracts only entries whose key maps to a relative path; null skips an entry.</summary>
    int ExtractMatching(string archivePath, string destinationDir, Func<string, string?> relativePath);

    /// <summary>Extracts a plain zip, preserving the original ZipFile-based behaviour.</summary>
    int ExtractZipSafely(string zipPath, string destinationDir);

    /// <summary>Extracts file entries after stripping a common top-level folder.</summary>
    int ExtractWithCommonPrefix(string archivePath, string destinationDir);

    /// <summary>Finds the shared top-level folder of a set of archive keys.</summary>
    string FindCommonArchivePrefix(IReadOnlyList<string?> keys);
}
