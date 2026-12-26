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

using System.Linq;
using System.Text.RegularExpressions;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Cleans scene/release-style game names into human-readable search/display titles.
/// </summary>
public static class GameTitleCleaner
{
    private static readonly Regex SceneSuffixRegex =
        new(@"\s*-[A-Za-z0-9_.]+$", RegexOptions.Compiled);
    private static readonly Regex SimpleSceneSuffixRegex =
        new(@"-[A-Za-z0-9]+$", RegexOptions.Compiled);
    private static readonly Regex YearSuffixRegex =
        new(@"\s*[\(\-]\s*\d{4}\s*[\)]?\s*$", RegexOptions.Compiled);
    private static readonly string[] EditionNames = { "Deluxe", "Ultimate", "Gold", "GOTY", "Complete", "Enhanced", "Remastered", "Definitive" };
    private static readonly Regex[] EditionRegexes =
        EditionNames.Select(p => new Regex(
            $@"\s*-?\s*{p}\s*(Edition)?\s*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase)).ToArray();
    private static readonly Regex PrefixRegex =
        new(@"^(Custom|Rune|Razor|PLAZA|CODEX|RELOADED|FLT|SKIDROW|CPY|PROPHET|HOODLUM|SiMPLEX)\s+",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex WhitespaceRegex =
        new(@"\s+", RegexOptions.Compiled);

    /// <summary>
    /// Cleans a game title used for store searches, preserving dots/underscore replacement even when
    /// the input already contains spaces and collapsing repeated whitespace.
    /// </summary>
    public static string CleanGameName(string gameName) =>
        CleanCore(
            gameName,
            stripPrefixes: false,
            replaceSeparatorsOnlyWithoutSpaces: false,
            allowSeparatorInSceneSuffix: false,
            collapseWhitespace: true);

    /// <summary>
    /// Converts a raw scene/release folder name into a human-readable game display name.
    /// e.g. "Custom_Alan.Wake.2.Deluxe.Edition-InsaneRamZes" → "Alan Wake 2"
    /// </summary>
    public static string CleanFolderName(string folderName) =>
        CleanCore(
            folderName,
            stripPrefixes: true,
            replaceSeparatorsOnlyWithoutSpaces: true,
            allowSeparatorInSceneSuffix: true,
            collapseWhitespace: false);

    private static string CleanCore(
        string title,
        bool stripPrefixes,
        bool replaceSeparatorsOnlyWithoutSpaces,
        bool allowSeparatorInSceneSuffix,
        bool collapseWhitespace)
    {
        var cleaned = title;

        // Replace underscores and dots with spaces if used as word separators. Both are checked
        // against the original name: "Custom_Alan.Wake.2" mixes them, and replacing "_" first
        // used to add a space that then skipped the dots.
        if (!replaceSeparatorsOnlyWithoutSpaces || !cleaned.Contains(' '))
            cleaned = cleaned.Replace('_', ' ').Replace('.', ' ');

        // Remove scene/release group suffixes like "-InsaneRamZes", "-CODEX", "-FLT", etc.
        cleaned = (allowSeparatorInSceneSuffix ? SceneSuffixRegex : SimpleSceneSuffixRegex).Replace(cleaned, "");

        // Remove year suffixes like "(2024)", "- 2024"
        cleaned = YearSuffixRegex.Replace(cleaned, "");

        // Remove edition suffixes
        foreach (var editionRegex in EditionRegexes)
        {
            cleaned = editionRegex.Replace(cleaned, "");
        }

        // Remove scene/release group prefixes that appear before the real game name
        if (stripPrefixes)
            cleaned = PrefixRegex.Replace(cleaned, "");

        if (collapseWhitespace)
            cleaned = WhitespaceRegex.Replace(cleaned, " ");

        return cleaned.Trim();
    }
}
