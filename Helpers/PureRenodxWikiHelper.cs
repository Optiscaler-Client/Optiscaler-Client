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
using System.Text.RegularExpressions;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Pure parsing of the RenoDX project's "Mods" wiki table. Extracted from <c>RenodxModsService</c>
/// so the header/badge rules can be regression-tested without network, cache or Avalonia.
/// Rows are a BCL-only DTO; the service maps them onto its persisted model.
/// </summary>
public static class PureRenodxWikiHelper
{
    /// <summary>One row of the parsed table, with non-machine-readable badge URLs left null.</summary>
    public sealed record ModsRow(string GameName, string? SnapshotUrl, string? NexusUrl);

    private static readonly Regex SnapshotLinkRegex = new(@"\[!\[Snapshot\]\([^)]*\)\]\(([^)]+)\)", RegexOptions.Compiled);
    private static readonly Regex NexusLinkRegex = new(@"\[!\[Nexus Mods\]\([^)]*\)\]\(([^)]+)\)", RegexOptions.Compiled);

    /// <summary>
    /// Parses the "| Name | Maintainer | Links | Status |" table. The Game column is plain text,
    /// except for a few rows that wrap the name in a markdown link (stripped to the visible text).
    /// Links holds 0-2 badge links in either order, extracted by exact alt text rather than by
    /// assuming a fixed owner/repo: every maintainer hosts their own Snapshot build.
    /// </summary>
    public static List<ModsRow> ParseModsTable(string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var headerIndex = -1;
        for (int i = 0; i < lines.Length; i++)
        {
            var cells = lines[i].Trim().Split('|');
            if (cells.Length < 4) continue;
            // The column is literally "Name", not "Game" — an earlier guess silently emptied the
            // whole list because this header was never found.
            if (string.Equals(cells[1].Trim(), "Name", StringComparison.OrdinalIgnoreCase) &&
                cells[2].Trim().StartsWith("Maintainer", StringComparison.OrdinalIgnoreCase))
            {
                headerIndex = i;
                break;
            }
        }
        if (headerIndex < 0) return new List<ModsRow>();

        var entries = new List<ModsRow>();
        for (int i = headerIndex + 2; i < lines.Length; i++) // +2 skips the header and its "|---|" separator row
        {
            var line = lines[i].Trim();
            if (!line.StartsWith("|")) break;

            var cells = line.Split('|');
            if (cells.Length < 4) continue;

            var gameName = Regex.Replace(cells[1].Trim(), @"\[([^\]]*)\]\([^)]*\)", "$1").Trim();
            if (gameName.Length == 0) continue;

            var linksCell = cells[3];
            var snapshotMatch = SnapshotLinkRegex.Match(linksCell);
            var nexusMatch = NexusLinkRegex.Match(linksCell);

            entries.Add(new ModsRow(
                gameName,
                snapshotMatch.Success ? snapshotMatch.Groups[1].Value.Trim() : null,
                nexusMatch.Success ? nexusMatch.Groups[1].Value.Trim() : null));
        }

        return entries;
    }
}
