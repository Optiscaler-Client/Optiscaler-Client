using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class VersionComparerTests
{
    [Theory]
    // Numeric segments must be compared as numbers, not as strings ("10" > "9").
    [InlineData("0.9.10", "0.9.9")]
    [InlineData("1.0.0", "0.99.99")]
    [InlineData("0.9.6", "0.9.5-pre9")]
    [InlineData("v0.9.10", "0.9.9")]
    [InlineData("1.0.0-nightly-20260910", "0.9.5")]
    // A stable release outranks any prerelease with the same numeric parts.
    [InlineData("0.9.5", "0.9.5-pre4")]
    // Build metadata is treated as a suffix here (unlike strict SemVer precedence), so stable wins.
    [InlineData("0.9.5", "0.9.5+build.123")]
    [InlineData("0.9.5+build.10", "0.9.5+build.2")]
    // Prerelease stages: rc > beta > pre > alpha > unrecognized suffixes.
    [InlineData("0.9.5-rc1", "0.9.5-beta9")]
    [InlineData("0.9.5-rc1", "0.9.5-pre9")]
    [InlineData("0.9.5-beta1", "0.9.5-pre9")]
    [InlineData("0.9.5-pre1", "0.9.5-alpha9")]
    [InlineData("0.9.5-beta2", "0.9.5-alpha1")]
    [InlineData("0.9.5-alpha1", "0.9.5-dev1")]
    // Same stage: the first numeric index is compared numerically (10 > 9), even inside a longer tag.
    [InlineData("0.9.5-pre66", "0.9.5-pre9")]
    [InlineData("0.9.5-pre10-build1", "0.9.5-pre9-build1")]
    // An index that overflows int falls back to 0, so it sorts as older than "pre1".
    [InlineData("0.9.5-pre1", "0.9.5-pre2147483648")]
    // Dated nightlies sort by date, case-insensitively; a dated nightly beats a legacy undated one.
    [InlineData("nightly-20260910", "nightly-20260909")]
    [InlineData("NIGHTLY-20260910", "nightly-20260909")]
    [InlineData("nightly-20260910", "nightly")]
    // With equal dates, the remaining tag text breaks the tie.
    [InlineData("nightly-20260910-b", "nightly-20260910-a")]
    // A legacy nightly with numeric parts outranks a bare nightly tag.
    [InlineData("0.7-old_nightly", "nightly")]
    // At equal numeric parts, the stable build is newer than the nightly build.
    [InlineData("0.9.5", "0.9.5-nightly-20260910")]
    [InlineData("0.9.5", "0.9.4-nightly-20260910")]
    // "latest"/"rolling" always rank above concrete versions, case-insensitively.
    [InlineData("rolling", "0.9.5")]
    [InlineData("latest", "nightly-20260910")]
    [InlineData("LATEST", "0.9.5")]
    [InlineData("Rolling", "0.9.5")]
    public void Compare_IsAntisymmetricWhenNewerVersionSortsFirst(string newer, string older)
    {
        Assert.True(VersionComparer.Instance.Compare(newer, older) > 0, $"Expected '{newer}' to be newer than '{older}'.");
        Assert.True(VersionComparer.Instance.Compare(older, newer) < 0, $"Expected '{older}' to be older than '{newer}'.");
    }

    [Theory]
    // Numeric parts and suffixes are equal, so ordering falls back to string.Compare.
    [InlineData("1.0", "1.0.0")]
    [InlineData("0.9.5-pre2", "0.9.5-preview2")]
    public void Compare_FallsBackToStringOrderForEquivalentNumericParts(string older, string newer)
    {
        Assert.True(VersionComparer.Instance.Compare(older, newer) < 0);
        Assert.True(VersionComparer.Instance.Compare(newer, older) > 0);
    }

    [Theory]
    [InlineData("0.9.5", "0.9.5")]
    [InlineData("0.9.5-alpha1", "0.9.5-alpha1")]
    [InlineData("nightly-20260910", "nightly-20260910")]
    [InlineData("latest", "rolling")]
    [InlineData("LATEST", "latest")]
    public void Compare_ReturnsZeroForEquivalentVersions(string x, string y)
        => Assert.Equal(0, VersionComparer.Instance.Compare(x, y));

    [Fact]
    public void Compare_TreatsNullAsOlderThanAnyVersion()
    {
        Assert.Equal(0, VersionComparer.Instance.Compare(null, null));
        Assert.True(VersionComparer.Instance.Compare(null, "0.9.5") < 0);
        Assert.True(VersionComparer.Instance.Compare("0.9.5", null) > 0);
    }

    [Fact]
    public void Compare_TreatsEmptyStringAsOlderThanConcreteButNewerThanNightly()
    {
        Assert.True(VersionComparer.Instance.Compare("", "0.9.5") < 0);
        Assert.True(VersionComparer.Instance.Compare("0.9.5", "") > 0);
        // With no numeric parts of its own, empty counts as the non-nightly side of a nightly
        // comparison and therefore sorts above the nightly tag.
        Assert.True(VersionComparer.Instance.Compare("", "nightly") > 0);
        Assert.True(VersionComparer.Instance.Compare("", "nightly-20260910") > 0);
        // "rolling" is detected by exact equality, so a leading space is just an empty numeric part.
        Assert.True(VersionComparer.Instance.Compare(" Rolling", "0.9.5") < 0);
    }

    [Fact]
    public void Instance_SortsMixedVersionListFromNewestToOldest()
    {
        var versions = new[]
        {
            "0.9.5-alpha1", "rolling", "0.9.5", "nightly-20260909",
            "1.0.0", "0.9.5-beta2", "nightly-20260910"
        };

        var sorted = versions.OrderByDescending(v => v, VersionComparer.Instance).ToArray();

        Assert.Equal(new[]
        {
            "rolling", "1.0.0", "0.9.5", "0.9.5-beta2", "0.9.5-alpha1",
            "nightly-20260910", "nightly-20260909"
        }, sorted);
    }
}
