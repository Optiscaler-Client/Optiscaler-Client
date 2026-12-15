using System.Text.Json;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models.Help;
using Xunit;

namespace OptiscalerClient.Tests;

public class AppJsonContextTests
{
    [Fact]
    public void Serialize_GoldenOutputForSimpleDictionaryUsesSharedIndentedOptions()
    {
        var json = AppJson.Serialize(new Dictionary<string, string> { ["k"] = "v" });

        Assert.Equal("{\n  \"k\": \"v\"\n}", Normalize(json));
        Assert.Equal("v", AppJson.Deserialize<Dictionary<string, string>>(json)!["k"]);
    }

    [Fact]
    public void ScanCache_KeysAreUnchangedAndRoundTripThroughSharedOptions()
    {
        var entry = new ScanAnalysisCacheEntry { DlssVersion = "1.0", DlssViaOptiscaler = true };
        // Options-less serializer output is the legacy on-disk contract for this cache.
        var legacy = JsonSerializer.Serialize(new Dictionary<string, ScanAnalysisCacheEntry> { ["game"] = entry });

        var loaded = AppJson.Deserialize<Dictionary<string, ScanAnalysisCacheEntry>>(legacy);

        Assert.NotNull(loaded);
        Assert.Equal("1.0", loaded!["game"].DlssVersion);
        Assert.True(loaded["game"].DlssViaOptiscaler);

        var emitted = AppJson.Serialize(loaded);
        using var doc = JsonDocument.Parse(emitted);
        var names = PropertyNames(doc.RootElement).ToList();
        Assert.Contains("game", names);
        Assert.Contains("DirectoryWriteStampUtc", names);
        Assert.Contains("DlssVersion", names);
        Assert.Contains("DlssViaOptiscaler", names);
        Assert.DoesNotContain("DlssVersionLowerCase", names); // no naming policy was introduced
        Assert.DoesNotContain("dlssVersion", names);
        Assert.Equal(loaded["game"].DlssVersion,
            AppJson.Deserialize<Dictionary<string, ScanAnalysisCacheEntry>>(emitted)!["game"].DlssVersion);
    }

    [Fact]
    public void HelpPages_DeserializesExactJsonPropertyNamesWithoutChangingKeys()
    {
        const string json = """
            {"pages":[{"id":"about","title":"About & Feedback","icon":"&#xF4A4;","sections":[{"type":"app-info"}]}]}
            """;

        var config = AppJson.Deserialize<HelpPageConfig>(json);

        Assert.NotNull(config);
        var page = Assert.Single(config!.Pages);
        Assert.Equal("about", page.Id);
        Assert.Equal("About & Feedback", page.Title);
        Assert.Equal("&#xF4A4;", page.Icon);
        Assert.Equal("app-info", Assert.Single(page.Sections).Type);

        var emitted = AppJson.Serialize(config);
        using var actual = JsonDocument.Parse(emitted);
        using var legacy = JsonDocument.Parse(JsonSerializer.Serialize(config));
        foreach (var name in PropertyNames(actual.RootElement))
            Assert.Contains(name, PropertyNames(legacy.RootElement));
        var names = PropertyNames(actual.RootElement).ToList();
        Assert.Contains("pages", names);
        Assert.Contains("id", names);
        Assert.Contains("title", names);
        Assert.Contains("sections", names);
        Assert.Contains("type", names);
        Assert.DoesNotContain("Pages", names);
    }

    private static string Normalize(string json) => json.Replace("\r\n", "\n");

    private static IEnumerable<string> PropertyNames(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                yield return property.Name;
                foreach (var nested in PropertyNames(property.Value)) yield return nested;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
                foreach (var nested in PropertyNames(item)) yield return nested;
        }
    }
}
