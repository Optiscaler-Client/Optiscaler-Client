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
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>
/// App.axaml.cs loads a single language dictionary at a time, so a missing key renders as
/// empty text instead of falling back to English. Keep every Strings.*.axaml in sync.
/// </summary>
public class LocalizationTests
{
    private static string LanguageDirectory => Path.Combine(AppContext.BaseDirectory, "Languages");

    private static string EnglishFile => Path.Combine(LanguageDirectory, "Strings.en.axaml");

    private static IReadOnlyList<string> LanguageFiles()
        => Directory.GetFiles(LanguageDirectory, "Strings.*.axaml")
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToArray();

    [Fact]
    public void AllLanguagesUseTheSameKeysAsEnglish()
    {
        var files = LanguageFiles();
        Assert.Equal(15, files.Count);

        var englishKeys = ReadEntries(EnglishFile).Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);

        foreach (var file in files.Where(file => !string.Equals(file, EnglishFile, StringComparison.Ordinal)))
        {
            var keys = ReadEntries(file).Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
            var language = LanguageName(file);

            var missing = englishKeys.Except(keys, StringComparer.Ordinal).OrderBy(key => key).ToArray();
            var extra = keys.Except(englishKeys, StringComparer.Ordinal).OrderBy(key => key).ToArray();

            Assert.True(missing.Length == 0, $"{language} is missing keys: {string.Join(", ", missing)}");
            Assert.True(extra.Length == 0, $"{language} has obsolete keys: {string.Join(", ", extra)}");
        }
    }

    [Fact]
    public void NoLanguageHasDuplicateKeys()
    {
        foreach (var file in LanguageFiles())
        {
            var duplicates = ReadEntries(file)
                .GroupBy(entry => entry.Key, StringComparer.Ordinal)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .ToArray();

            Assert.True(duplicates.Length == 0,
                $"{LanguageName(file)} has duplicate keys: {string.Join(", ", duplicates)}");
        }
    }

    [Fact]
    public void NoLanguageHasEmptyTranslations()
    {
        foreach (var file in LanguageFiles())
        {
            var empty = ReadEntries(file)
                .Where(entry => string.IsNullOrWhiteSpace(entry.Value))
                .Select(entry => entry.Key)
                .ToArray();

            Assert.True(empty.Length == 0,
                $"{LanguageName(file)} has empty values: {string.Join(", ", empty)}");
        }
    }

    [Fact]
    public void FormatPlaceholdersMatchEnglish()
    {
        var english = ReadEntries(EnglishFile)
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);

        foreach (var file in LanguageFiles().Where(file => !string.Equals(file, EnglishFile, StringComparison.Ordinal)))
        {
            var language = LanguageName(file);
            foreach (var entry in ReadEntries(file))
            {
                if (!english.TryGetValue(entry.Key, out var expected))
                    continue; // reported by AllLanguagesUseTheSameKeysAsEnglish

                var expectedPlaceholders = Placeholders(expected);
                var actualPlaceholders = Placeholders(entry.Value);
                Assert.True(expectedPlaceholders.SequenceEqual(actualPlaceholders),
                    $"{language}/{entry.Key} placeholders differ from English: " +
                    $"[{string.Join(", ", expectedPlaceholders)}] vs [{string.Join(", ", actualPlaceholders)}]");
            }
        }
    }

    /// <summary>
    /// Guards both halves of the UI contract: Txt* lookups in XAML/C# must exist in every
    /// language dictionary, and Br*/Icon.* resource references must exist in a dictionary.
    /// Language dictionaries come from the test csproj's CopyToOutputDirectory items;
    /// the source scan walks up from the test assembly to the app project root.
    /// </summary>
    [Fact]
    public void AllReferencedResourceKeysAreDefined()
    {
        var definedTextKeys = ReadEntries(EnglishFile)
            .Select(entry => entry.Key)
            .ToHashSet(StringComparer.Ordinal);

        var sourceRoot = FindSourceRoot();
        var dictionaries = new[] { Path.Combine(sourceRoot, "App.axaml") }
            .Concat(Directory.GetFiles(Path.Combine(sourceRoot, "Styles"), "*.axaml"))
            .Concat(Directory.GetFiles(Path.Combine(sourceRoot, "Views"), "*.axaml"));
        var definedResourceKeys = dictionaries
            .SelectMany(file => ReadEntries(file).Select(entry => entry.Key))
            .Where(IsResourceKey)
            .ToHashSet(StringComparer.Ordinal);

        var sourceFiles = Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".cs", StringComparison.Ordinal) ||
                           path.EndsWith(".axaml", StringComparison.Ordinal))
            .Where(path => path.Split(Path.DirectorySeparatorChar).All(part => part is not ("bin" or "obj" or "tests")))
            .ToArray();
        Assert.NotEmpty(sourceFiles);

        var missing = new List<string>();

        void Verify(string key, string file)
        {
            if (!IsResourceKey(key))
                return;

            var defined = key.StartsWith("Txt", StringComparison.Ordinal)
                ? definedTextKeys.Contains(key)
                : definedResourceKeys.Contains(key);

            if (!defined)
                missing.Add($"{Path.GetRelativePath(sourceRoot, file)}: {key}");
        }

        foreach (var file in sourceFiles)
        {
            var text = File.ReadAllText(file);

            foreach (Match match in XamlResourcePattern.Matches(text))
                Verify(match.Groups["key"].Value, file);

            if (file.EndsWith(".cs", StringComparison.Ordinal))
                foreach (Match match in CodeResourceLookupPattern.Matches(text))
                    Verify(match.Groups["key"].Value, file);
        }

        Assert.True(missing.Count == 0,
            "Referenced resource keys are not defined: " +
            string.Join(", ", missing.OrderBy(entry => entry, StringComparer.Ordinal)));
    }

    /// <summary>
    /// help-pages.json drives the Help UI: every property ending in "Key" (titleKey, contentKey,
    /// labelKey, textKey, linkLabelKey, ...) must resolve in English and in every language, and
    /// the four formerly untitled About-page sections must keep their localized titles wired up.
    /// </summary>
    [Fact]
    public void HelpPageKeyReferencesExistInEnglishAndAllLanguages()
    {
        var sourceRoot = FindSourceRoot();
        var helpPagesPath = Path.Combine(sourceRoot, "assets", "configs", "help-pages.json");
        Assert.True(File.Exists(helpPagesPath), $"Missing {helpPagesPath}");

        var references = new List<(string Path, string Key)>();
        void Walk(System.Text.Json.JsonElement element, string trail)
        {
            switch (element.ValueKind)
            {
                case System.Text.Json.JsonValueKind.Object:
                    foreach (var property in element.EnumerateObject())
                    {
                        var childTrail = $"{trail}.{property.Name}";
                        if (property.Name.EndsWith("Key", StringComparison.Ordinal))
                        {
                            Assert.Equal(System.Text.Json.JsonValueKind.String, property.Value.ValueKind);
                            var key = property.Value.GetString();
                            if (!string.IsNullOrWhiteSpace(key))
                                references.Add((childTrail, key));
                        }
                        else
                        {
                            Walk(property.Value, childTrail);
                        }
                    }
                    break;
                case System.Text.Json.JsonValueKind.Array:
                    var index = 0;
                    foreach (var item in element.EnumerateArray())
                        Walk(item, $"{trail}[{index++}]");
                    break;
            }
        }

        using (var document = System.Text.Json.JsonDocument.Parse(File.ReadAllText(helpPagesPath)))
            Walk(document.RootElement, "root");

        Assert.NotEmpty(references);
        var inputs = new[] { "TxtVersionMgmtInfoTitle", "TxtDonateTitle", "TxtHelpAppInfoTitle", "TxtHelpFeedbackTitle" };
        foreach (var key in inputs)
            Assert.Contains(references, reference => reference.Key == key);

        var dictionaries = LanguageFiles().ToDictionary(
            file => LanguageName(file),
            file => ReadEntries(file).Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal),
            StringComparer.Ordinal);

        var missing = new List<string>();
        foreach (var (jsonPath, key) in references)
            foreach (var (language, keys) in dictionaries)
                if (!keys.Contains(key))
                    missing.Add($"{language}: {key} ({jsonPath})");

        Assert.True(missing.Count == 0,
            "help-pages.json references missing localization keys: " +
            string.Join("; ", missing.OrderBy(entry => entry, StringComparer.Ordinal)));
    }

    private static readonly Regex XamlResourcePattern = new(
        @"\{(?:StaticResource|DynamicResource)\s+(?<key>[A-Za-z_][\w.]*)\s*\}",
        RegexOptions.Compiled);

    // Localization helpers used in code-behind: FindResource/TryFindResource,
    // GetResourceString and the short Resource/Res aliases.
    private static readonly Regex CodeResourceLookupPattern = new(
        @"\b(?:FindResource|TryFindResource|GetResourceString|GetString|Resource|Res)\s*\(\s*""(?<key>Txt[A-Za-z0-9_]+)""",
        RegexOptions.Compiled);

    private static bool IsResourceKey(string key)
        => key.StartsWith("Txt", StringComparison.Ordinal) ||
           key.StartsWith("Br", StringComparison.Ordinal) ||
           key.StartsWith("Icon.", StringComparison.Ordinal);

    private static string FindSourceRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "OptiscalerClient.csproj")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new InvalidOperationException(
            $"Could not locate OptiscalerClient.csproj above {AppContext.BaseDirectory}.");
    }

    private static string[] Placeholders(string value)
        => Regex.Matches(value, @"\{\d+\}")
            .Select(match => match.Value)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(placeholder => placeholder, StringComparer.Ordinal)
            .ToArray();

    private static string LanguageName(string file)
        => Path.GetFileNameWithoutExtension(file)["Strings.".Length..];

    private static List<(string Key, string Value)> ReadEntries(string path)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var document = XDocument.Load(path);

        return document.Descendants()
            .Where(element => element.Attribute(x + "Key") is not null)
            .Select(element => (Key: element.Attribute(x + "Key")!.Value, Value: element.Value))
            .ToList();
    }
}
