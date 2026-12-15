using System.Text;
using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class IniDocumentTests
{
    [Fact]
    public void Parse_PreservesBomEachLineEndingAndCommentsVerbatim()
    {
        var text = "\uFEFF[General]\r\n; comment\r\nKey = old\n\n[Plugins]\r\nB=2\r\n";

        var doc = IniDocument.Parse(text);

        Assert.True(doc.HasBom);
        Assert.Equal("\r\n", doc.NewLine);
        Assert.Equal(text, doc.ToText());
        Assert.Equal("old", doc.GetValue("general", "key"));
        Assert.Equal("2", doc.GetValue("Plugins", "B"));
        Assert.Null(doc.GetValue("Missing", "B"));
    }

    [Fact]
    public void DlssgStyle_ReplacesValueInPlaceKeepingCommentsAndCrLf()
    {
        var text = "[Logging]\r\n; note\r\nDirectory = logs\r\nEnabled=true\r\n";

        var doc = IniDocument.Parse(text);
        Assert.True(doc.SetValue("Logging", "Directory", "newdir", IniWriteOptions.DlssgSm86));

        Assert.Equal("[Logging]\r\n; note\r\nDirectory=newdir\r\nEnabled=true\r\n", doc.ToText());
    }

    [Fact]
    public void DlssgStyle_InsertsAfterLastSettingBeforeTrailingComments()
    {
        var text = "[Logging]\r\nEnabled=true\r\n; tail comment\r\n";

        var doc = IniDocument.Parse(text);
        doc.SetValue("Logging", "NewKey", "1", IniWriteOptions.DlssgSm86);

        Assert.Equal("[Logging]\r\nEnabled=true\r\nNewKey=1\r\n; tail comment\r\n", doc.ToText());
    }

    [Fact]
    public void DlssgStyle_AppendsMissingSectionWithOneBlankLine()
    {
        var text = "[General]\r\nA=1\r\n";

        var doc = IniDocument.Parse(text);
        doc.SetValue("New", "K", "v", IniWriteOptions.DlssgSm86);

        Assert.Equal("[General]\r\nA=1\r\n\r\n[New]\r\nK=v\r\n", doc.ToText());
    }

    [Fact]
    public void AmdStyle_PreservesKeySpacingAndIndentationWhenReplacing()
    {
        var text = "[Common]\nEnable = 0   \nOther=1\n";

        var doc = IniDocument.Parse(text);
        doc.SetValue("Common", "Enable", "1", IniWriteOptions.AmdNrBridge);

        Assert.Equal("[Common]\nEnable = 1\nOther=1\n", doc.ToText());
    }

    [Fact]
    public void AmdStyle_InsertsNewKeyRightBelowSectionHeader()
    {
        var text = "[Common]\nA=1\nB=2\n";

        var doc = IniDocument.Parse(text);
        doc.SetValue("Common", "New", "v", IniWriteOptions.AmdNrBridge);

        Assert.Equal("[Common]\nNew=v\nA=1\nB=2\n", doc.ToText());
    }

    [Fact]
    public void AmdStyle_TrimsTrailingWhitespaceBeforeAppendingNewSection()
    {
        var text = "[Common]\nA=1\n\n\n";

        var doc = IniDocument.Parse(text);
        doc.SetValue("New", "K", "v", IniWriteOptions.AmdNrBridge);

        Assert.Equal("[Common]\nA=1\n\n[New]\nK=v\n", doc.ToText());
    }

    [Fact]
    public void OptiScalerStyle_UpdatesSpacedKeyTheLegacyEditorMissed()
    {
        // OptiScaler writes "Key = Value" when it saves from its menu; the old StartsWith("Key=")
        // check appended a duplicate instead of updating the real setting.
        var doc = IniDocument.Parse("[General]\nUpscaleRatio = 1\n");
        doc.SetValue("General", "UpscaleRatio", "2", IniWriteOptions.OptiScaler);

        Assert.Equal("[General]\nUpscaleRatio=2\n", doc.ToText());
        Assert.Equal("2", doc.GetValue("General", "UpscaleRatio"));
    }

    [Fact]
    public void OptiScalerStyle_InsertsBeforeNextSection()
    {
        var text = "[General]\nA=1\n\n[Plugins]\nB=2\n";

        var doc = IniDocument.Parse(text);
        doc.SetValue("General", "New", "v", IniWriteOptions.OptiScaler);

        Assert.Equal("[General]\nA=1\n\nNew=v\n[Plugins]\nB=2\n", doc.ToText());
    }

    [Fact]
    public void OptiScalerStyle_AppendsMissingSectionDirectly()
    {
        var text = "[General]\nA=1\n";

        var doc = IniDocument.Parse(text);
        doc.SetValue("New", "K", "v", IniWriteOptions.OptiScaler);

        Assert.Equal("[General]\nA=1\n[New]\nK=v\n", doc.ToText());
    }

    [Fact]
    public void Entries_SkipsCommentsAndKeepsFileOrder()
    {
        var doc = IniDocument.Parse("[A]\n; x=ignored\n# y=ignored\nOne=1\n\n[B]\nTwo=2\nOne=3\n");

        var entries = doc.Entries;

        Assert.Equal(3, entries.Count);
        Assert.Equal(new IniEntry("A", "One", "1"), entries[0]);
        Assert.Equal(new IniEntry("B", "Two", "2"), entries[1]);
        Assert.Equal(new IniEntry("B", "One", "3"), entries[2]);
        Assert.Equal("1", doc.GetValue("A", "ONE")); // first occurrence wins
    }

    [Fact]
    public void LoadAndSave_RoundTripUtf8Bom()
    {
        var dir = Path.Combine(Path.GetTempPath(), "optic-ini-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "test.ini");
        try
        {
            var bytes = new UTF8Encoding(true).GetBytes("\uFEFF[General]\r\nA=1\r\n");
            File.WriteAllBytes(path, bytes);

            var doc = IniDocument.Load(path);
            doc.SetValue("General", "A", "2");

            var actual = File.ReadAllBytes(doc.SaveAndReturnPath(path));
            Assert.Equal(bytes.Take(3), actual.Take(3));
            Assert.Equal("[General]\r\nA=2\r\n", Encoding.UTF8.GetString(actual, 3, actual.Length - 3));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}

internal static class IniDocumentTestExtensions
{
    // Save is void in production code; tests use this helper to avoid a second filesystem read
    // before checking the bytes.
    public static string SaveAndReturnPath(this IniDocument document, string path)
    {
        document.Save(path);
        return path;
    }
}
