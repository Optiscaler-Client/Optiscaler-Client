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
using System.Linq;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Pure template-driven INI generation: overlays profile settings onto an existing OptiScaler.ini
/// template. Extracted from <c>ProfileManagementService</c> so the override/insert rules can be
/// regression-tested without disk access, embedded resources, <c>DateTime.Now</c> or Avalonia.
/// </summary>
public static class PureIniTemplateMergeHelper
{
    /// <summary>
    /// Returns the template with every configured (section, key) applied in place. Settings the
    /// template doesn't already contain are appended to their section, or as a new section at the
    /// end. <paramref name="headerLines"/> are emitted verbatim before the template body (the
    /// caller owns their generated-at timestamp).
    /// </summary>
    public static string MergeTemplate(
        string templateContent,
        IReadOnlyDictionary<string, Dictionary<string, string>> iniSettings,
        IReadOnlyList<string> headerLines)
    {
        var lines = templateContent.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
        var modifiedLines = new List<string>(headerLines);
        string? currentSection = null;

        // Tracks (section, key) pairs actually found and overridden while walking the template, so
        // anything left over afterward is a profile setting the template didn't already contain —
        // e.g. a key added by a newer OptiScaler release than whatever version's ini this game has.
        var applied = new HashSet<(string Section, string Key)>();

        // Index in modifiedLines right after each section's last line, so missing keys for that
        // section can be inserted in the right place afterward.
        var sectionEndIndex = new Dictionary<string, int>();
        string? sectionForInsert = null;

        foreach (var line in lines)
        {
            var trimmed = line.Trim();

            if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
            {
                if (sectionForInsert != null)
                    sectionEndIndex[sectionForInsert] = modifiedLines.Count;

                currentSection = trimmed.Substring(1, trimmed.Length - 2);
                sectionForInsert = currentSection;
                modifiedLines.Add(line);
                continue;
            }

            if (!string.IsNullOrWhiteSpace(trimmed) &&
                !trimmed.StartsWith(";") &&
                trimmed.Contains("=") &&
                currentSection != null)
            {
                var parts = trimmed.Split(new[] { '=' }, 2);
                if (parts.Length == 2)
                {
                    var key = parts[0].Trim();

                    if (iniSettings.TryGetValue(currentSection, out var sectionSettings) &&
                        sectionSettings.TryGetValue(key, out var newValue))
                    {
                        modifiedLines.Add($"{key}={newValue}");
                        applied.Add((currentSection, key));
                        continue;
                    }
                }
            }

            modifiedLines.Add(line);
        }
        if (sectionForInsert != null)
            sectionEndIndex[sectionForInsert] = modifiedLines.Count;

        // In-section inserts go bottom-up so each recorded index stays valid; profile order isn't
        // file order, so a running offset would push keys into the next section.
        var inSectionInserts = new List<(int At, List<string> Lines)>();
        foreach (var section in iniSettings)
        {
            var missing = section.Value
                .Where(kv => !applied.Contains((section.Key, kv.Key)))
                .Select(kv => $"{kv.Key}={kv.Value}")
                .ToList();
            if (missing.Count == 0) continue;

            if (sectionEndIndex.TryGetValue(section.Key, out var insertAt))
            {
                inSectionInserts.Add((insertAt, missing));
            }
            else
            {
                modifiedLines.Add("");
                modifiedLines.Add($"[{section.Key}]");
                modifiedLines.AddRange(missing);
            }
        }
        foreach (var (at, missing) in inSectionInserts.OrderByDescending(i => i.At))
            modifiedLines.InsertRange(at, missing);

        return string.Join(Environment.NewLine, modifiedLines);
    }
}
