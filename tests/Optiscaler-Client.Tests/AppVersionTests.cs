using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class AppVersionTests
{
    [Theory]
    [InlineData("OptiscalerClient-1.0.9-pre", "1.0.9-pre")]
    [InlineData("v1.0.9", "1.0.9")]
    [InlineData("1.0.9+abc123", "1.0.9")]
    [InlineData("OptiscalerClient-1.0.9", "1.0.9")]
    public void Normalize_StripsTagPrefixesAndBuildMetadata(string input, string expected)
        => Assert.Equal(expected, AppVersionLabel.Normalize(input));

    [Fact]
    public void Comparer_DoesNotTreatPrereleaseAsNewerThanStable()
    {
        var latest = AppVersionLabel.Normalize("OptiscalerClient-1.0.9-pre");
        var current = AppVersionLabel.Normalize("1.0.9");

        Assert.True(VersionComparer.Instance.Compare(latest, current) < 0);
    }

    [Fact]
    public void Comparer_DetectsNewerStableRelease()
    {
        var latest = AppVersionLabel.Normalize("OptiscalerClient-1.0.10");
        var current = AppVersionLabel.Normalize("1.0.9+hash");

        Assert.True(VersionComparer.Instance.Compare(latest, current) > 0);
    }
}
