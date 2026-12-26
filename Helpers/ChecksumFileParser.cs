// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later


namespace OptiscalerClient.Helpers;

/// <summary>Parses SHA256SUMS-style release sidecars without trusting filename suffixes.</summary>
public static class ChecksumFileParser
{
    public static string? FindSha256(string? checksumsText, string assetName)
    {
        if (string.IsNullOrWhiteSpace(checksumsText) || string.IsNullOrWhiteSpace(assetName))
            return null;

        foreach (var line in checksumsText.Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0) continue;

            var parts = trimmed.Split([' ', '*'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            // Exact filename only: an attacker-controlled "evil-<asset>" line must never supply
            // the pinned hash for <asset>. Case is insensitive (GitHub release assets vary).
            if (!string.Equals(parts[^1], assetName, StringComparison.OrdinalIgnoreCase)) continue;

            // Return the raw token, even if malformed: the caller compares it against the
            // downloaded file's SHA-256 and fails closed. Rejecting it here would instead
            // silently skip verification ("no published checksum") for a corrupted sidecar.
            return parts[0];
        }
        return null;
    }
}
