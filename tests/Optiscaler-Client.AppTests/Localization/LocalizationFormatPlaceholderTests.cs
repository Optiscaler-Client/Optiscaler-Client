using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace OptiscalerClient.Tests.Localization;

/// <summary>
/// Every localized string that goes through string.Format must use only the placeholder indexes
/// the English source uses: an extra "{2}" in a translation throws FormatException at runtime,
/// only in that language, only on that screen. Also pins the keys added for the anti-cheat
/// warnings, the FSR runtime version and the OptiScaler.ini verification.
/// </summary>
[Trait("OS", "Shared")]
public class LocalizationFormatPlaceholderTests
{
    private static readonly Regex Placeholder = new(@"(?<!\{)\{(\d+)(?:[,:][^}]*)?\}(?!\})", RegexOptions.Compiled);

    private static readonly Lazy<string> LanguagesDirectory = new(() => TestRepositoryLayout.LanguageDirectory);

    private static readonly Lazy<Dictionary<string, string>> English = new(() => Load("en"));

    private static Dictionary<string, string> Load(string languageTag)
        => TestRepositoryLayout.ReadLocalizationEntries(
                Path.Combine(LanguagesDirectory.Value, $"Strings.{languageTag}.axaml"), "String")
            .GroupBy(entry => entry.Key)
            .ToDictionary(group => group.Key, group => group.First().Value);

    private static HashSet<int> Indexes(string value) =>
        Placeholder.Matches(value).Select(m => int.Parse(m.Groups[1].Value)).ToHashSet();

    public static TheoryData<string> NonEnglishLanguages()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.GetFiles(LanguagesDirectory.Value, "Strings.*.axaml"))
        {
            var tag = Path.GetFileNameWithoutExtension(file).Replace("Strings.", string.Empty);
            if (!string.Equals(tag, "en", StringComparison.OrdinalIgnoreCase))
                data.Add(tag);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(NonEnglishLanguages))]
    public void Translation_NeverUsesAPlaceholderIndexEnglishDoesNotSupply(string languageTag)
    {
        var translated = Load(languageTag);

        var offenders = English.Value
            .Where(pair => translated.ContainsKey(pair.Key))
            .Select(pair =>
            {
                var englishMax = Indexes(pair.Value).DefaultIfEmpty(-1).Max();
                var extra = Indexes(translated[pair.Key]).Where(i => i > englishMax).ToList();
                return (pair.Key, extra);
            })
            .Where(t => t.extra.Count > 0)
            .Select(t => $"{t.Key} uses {{{string.Join("}, {", t.extra)}}}")
            .ToList();

        offenders.Should().BeEmpty($"Strings.{languageTag}.axaml would throw FormatException for: {string.Join("; ", offenders)}");
    }

    [Theory]
    [InlineData("TxtAntiCheatTitle", 0)]
    [InlineData("TxtAntiCheatDesc", 0)]
    [InlineData("TxtAntiCheatConfirmMsg", 1)]
    [InlineData("TxtAntiCheatInstallAnyway", 0)]
    [InlineData("TxtAntiCheatBulkMsg", 1)]
    [InlineData("TxtAntiCheatSkipGames", 0)]
    [InlineData("TxtFsrDiskVersionTip", 0)]
    [InlineData("TxtFsrRuntimeLabel", 1)]
    [InlineData("TxtFsrRuntimeTip", 0)]
    [InlineData("TxtFsrRuntimeMismatchTip", 0)]
    [InlineData("TxtIniVerifyTitle", 0)]
    [InlineData("TxtIniVerifyMsg", 1)]
    [InlineData("TxtIniVerifyReapply", 0)]
    [InlineData("TxtIniVerifyReapplyFailed", 1)]
    [InlineData("TxtIniVerifyBulkSummary", 1)]
    [InlineData("TxtBulkInstallFailedGames", 2)]
    public void NewKey_ExistsInEnglish_WithTheArgumentCountTheCodePasses(string key, int argumentCount)
    {
        English.Value.Should().ContainKey(key);
        Indexes(English.Value[key]).Should().BeEquivalentTo(Enumerable.Range(0, argumentCount),
            $"{key} is formatted with {argumentCount} argument(s)");
    }

    [Fact]
    public void AntiCheatTitle_HasNoBakedInWarningSymbol_InAnyLanguage()
    {
        // The Manage panel and the Games view badge draw their own warning icon.
        foreach (var file in Directory.GetFiles(LanguagesDirectory.Value, "Strings.*.axaml"))
        {
            var tag = Path.GetFileNameWithoutExtension(file).Replace("Strings.", string.Empty);
            Load(tag)["TxtAntiCheatTitle"].Should().NotContain("⚠", $"Strings.{tag}.axaml would show the icon twice");
        }
    }
}
