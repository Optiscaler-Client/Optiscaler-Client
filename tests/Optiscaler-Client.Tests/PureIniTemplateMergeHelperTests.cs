using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class PureIniTemplateMergeHelperTests
{
    private static readonly string[] Header = { "; generated header", "" };

    private static string Expected(params string[] lines) => string.Join(Environment.NewLine, lines);

    [Fact]
    public void MergeTemplate_OverridesExistingKeysAndKeepsComments()
    {
        var template = string.Join("\n", "[FrameGen]", "; keep this", "Enabled=false", "FGInput=auto", "", "[Upscaling]", "Quality=auto");
        var settings = new Dictionary<string, Dictionary<string, string>>
        {
            ["FrameGen"] = new() { ["Enabled"] = "true", ["FGInput"] = "dlssg" }
        };

        var result = PureIniTemplateMergeHelper.MergeTemplate(template, settings, Header);

        Assert.Equal(Expected(
            "; generated header", "", "[FrameGen]", "; keep this", "Enabled=true", "FGInput=dlssg", "", "[Upscaling]", "Quality=auto"), result);
    }

    [Fact]
    public void MergeTemplate_AppendsMissingKeysToEachSectionInProfileOrder()
    {
        var template = string.Join("\n", "[First]", "A=1", "Z=9", "", "[Second]", "B=2");
        // Profile order is deliberately the reverse of file order: bottom-up insertion must still
        // put First's missing key inside First and Second's inside Second.
        var settings = new Dictionary<string, Dictionary<string, string>>
        {
            ["Second"] = new() { ["NewB"] = "y" },
            ["First"] = new() { ["NewA"] = "x", ["A"] = "2" }
        };

        var result = PureIniTemplateMergeHelper.MergeTemplate(template, settings, Header);

        Assert.Equal(Expected(
            "; generated header", "", "[First]", "A=2", "Z=9", "", "NewA=x", "[Second]", "B=2", "NewB=y"), result);
    }

    [Fact]
    public void MergeTemplate_AddsBrandNewSectionsAtEnd()
    {
        var template = string.Join("\n", "[FrameGen]", "Enabled=false");
        var settings = new Dictionary<string, Dictionary<string, string>>
        {
            ["FrameGen"] = new() { ["Enabled"] = "true" },
            ["HUDFix"] = new() { ["HUDFix"] = "true" }
        };

        var result = PureIniTemplateMergeHelper.MergeTemplate(template, settings, Header);

        Assert.Equal(Expected(
            "; generated header", "", "[FrameGen]", "Enabled=true", "", "[HUDFix]", "HUDFix=true"), result);
    }

    [Fact]
    public void MergeTemplate_KeepsTemplateVerbatimWhenProfileIsEmpty()
    {
        var template = "[A]\r\nX=1\r\n; comment\r\n";

        var result = PureIniTemplateMergeHelper.MergeTemplate(template, new Dictionary<string, Dictionary<string, string>>(), Header);

        Assert.Equal(Expected("; generated header", "", "[A]", "X=1", "; comment", ""), result);
    }

    [Fact]
    public void MergeTemplate_TrimsKeysAndSplitsValuesOnFirstEqualsOnly()
    {
        var template = string.Join("\n", "[Upscaling]", "  Key  = old  ", "; Key=comment", "Untouched=1");
        var settings = new Dictionary<string, Dictionary<string, string>>
        {
            ["Upscaling"] = new() { ["Key"] = "new=value" }
        };

        var result = PureIniTemplateMergeHelper.MergeTemplate(template, settings, Header);

        Assert.Equal(Expected(
            "; generated header", "", "[Upscaling]", "Key=new=value", "; Key=comment", "Untouched=1"), result);
    }

    [Fact]
    public void MergeTemplate_UsesCaseSensitiveSectionAndKeyMatching()
    {
        var template = string.Join("\n", "[FrameGen]", "Enabled=false");
        var settings = new Dictionary<string, Dictionary<string, string>>
        {
            ["framegen"] = new() { ["ENABLED"] = "true" }
        };

        var result = PureIniTemplateMergeHelper.MergeTemplate(template, settings, Header);

        // Original behavior: a differently-cased section is a brand-new section, not an override.
        Assert.Equal(Expected(
            "; generated header", "", "[FrameGen]", "Enabled=false", "", "[framegen]", "ENABLED=true"), result);
    }

    [Fact]
    public void MergeTemplate_EmitsHeaderVerbatimWithNoTemplateBody()
    {
        var result = PureIniTemplateMergeHelper.MergeTemplate("", new Dictionary<string, Dictionary<string, string>>(), Header);

        // An empty template still contributes its single empty split segment.
        Assert.Equal(Expected("; generated header", "", ""), result);
    }
}
