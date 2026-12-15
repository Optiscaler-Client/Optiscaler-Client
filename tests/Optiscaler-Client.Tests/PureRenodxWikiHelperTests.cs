using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class PureRenodxWikiHelperTests
{
    private const string Row1 =
        "| Cyberpunk 2077 | clshortfuse | [![Nexus Mods]( badge )](https://nexus.example/cp) &middot; [![Snapshot]( badge )](https://example.com/cp.addon64) | Ready |";
    private const string Row2 =
        "| Hogwarts Legacy | mqhaji | [![Snapshot]( badge )](https://example.com/hl.addon64) | Ready |";

    private static string Table(string header, string rowSeparator, params string[] rows) =>
        string.Join("\n", new[] { header, rowSeparator }.Concat(rows));

    private const string Header = "| Name | Maintainer | Links | Status |";
    private const string Separator = "| --- | --- | --- | --- |";

    [Fact]
    public void ParseModsTable_FindsHeaderCaseInsensitivelyAndNormalizesCrLf()
    {
        var markdown = Table("| name | MAINTAINER | links | status |", Separator, Row1)
            .Replace("\n", "\r\n");

        var rows = PureRenodxWikiHelper.ParseModsTable(markdown);

        var row = Assert.Single(rows);
        Assert.Equal("Cyberpunk 2077", row.GameName);
        Assert.Equal("https://example.com/cp.addon64", row.SnapshotUrl);
        Assert.Equal("https://nexus.example/cp", row.NexusUrl);
    }

    [Fact]
    public void ParseModsTable_ExtractsBadgesInEitherOrder()
    {
        var rows = PureRenodxWikiHelper.ParseModsTable(Table(Header, Separator, Row1, Row2));

        Assert.Equal(2, rows.Count);
        Assert.Equal("https://example.com/cp.addon64", rows[0].SnapshotUrl);
        Assert.Equal("https://nexus.example/cp", rows[0].NexusUrl);
        Assert.Equal("https://example.com/hl.addon64", rows[1].SnapshotUrl);
        Assert.Null(rows[1].NexusUrl);
    }

    [Fact]
    public void ParseModsTable_StripsMarkdownLinkFromGameName()
    {
        var row = "| [Ori and the Blind Forest](https://github.com/org/repo/discussions/223) | steve |  | Ready |";

        var parsed = PureRenodxWikiHelper.ParseModsTable(Table(Header, Separator, row));

        Assert.Equal("Ori and the Blind Forest", Assert.Single(parsed).GameName);
    }

    [Fact]
    public void ParseModsTable_StopsAtFirstNonTableLineAndSkipsMalformedRows()
    {
        var markdown = string.Join("\n",
            Header,
            Separator,
            Row1,
            "| Single cell | x",
            "|  | someone |  | Ready |",
            "Some trailing prose after the table.",
            Row2);

        var rows = PureRenodxWikiHelper.ParseModsTable(markdown);

        var row = Assert.Single(rows);
        Assert.Equal("Cyberpunk 2077", row.GameName);
    }

    [Fact]
    public void ParseModsTable_LeavesUrlsNullWhenBadgesAreMissing()
    {
        var rows = PureRenodxWikiHelper.ParseModsTable(Table(Header, Separator,
            "| No links | someone |  | Unknown |",
            "| Nexus only | someone | [![Nexus Mods](badge)](https://nexus.example/x) | Unknown |"));

        Assert.Equal(2, rows.Count);
        Assert.Null(rows[0].SnapshotUrl);
        Assert.Null(rows[0].NexusUrl);
        Assert.Null(rows[1].SnapshotUrl);
        Assert.Equal("https://nexus.example/x", rows[1].NexusUrl);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a table at all")]
    [InlineData("| Game | Maintainer | Links | Status |\n| --- | --- | --- | --- |\n| A | b | c | d |")]
    [InlineData("| Name | Wrong | Links | Status |\n| --- | --- | --- | --- |\n| A | b | c | d |")]
    [InlineData("| Name | Maintainer | Links | Status |")]
    public void ParseModsTable_ReturnsEmptyForInvalidInput(string markdown)
        => Assert.Empty(PureRenodxWikiHelper.ParseModsTable(markdown));
}
