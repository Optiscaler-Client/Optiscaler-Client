using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.AppTests.Localization;

public class UserErrorFormatterTests
{
    [Fact]
    public void Describe_ReturnsSimpleMessage()
    {
        Assert.Equal("disk full", UserErrorFormatter.Describe(new InvalidOperationException("disk full")));
    }

    [Fact]
    public void Describe_AppendsDistinctInnerMessagesOnSeparateLines()
    {
        var ex = new InvalidOperationException("outer",
            new InvalidOperationException("middle",
                new ArgumentException("inner")));

        Assert.Equal("outer\nmiddle\ninner", UserErrorFormatter.Describe(ex));
    }

    [Fact]
    public void Describe_SkipsDuplicateAndBlankInnerMessages()
    {
        var ex = new InvalidOperationException("same",
            new InvalidOperationException("same",
                new InvalidOperationException("   ")));

        Assert.Equal("same", UserErrorFormatter.Describe(ex));
    }

    [Fact]
    public void Describe_UsesOutermostNonBlankMessageWhenOuterIsBlank()
    {
        var ex = new InvalidOperationException(" ", new ArgumentException("inner detail"));

        Assert.Equal("inner detail", UserErrorFormatter.Describe(ex));
    }

    [Fact]
    public void Describe_FallsBackToTypeNameWhenAllMessagesAreBlank()
    {
        Assert.Equal(nameof(InvalidOperationException),
            UserErrorFormatter.Describe(new InvalidOperationException("   ")));
    }

    [Fact]
    public void Format_SubstitutesDescribedDetailIntoLocalizedFormat()
    {
        var ex = new InvalidOperationException("outer", new ArgumentException("inner"));

        Assert.Equal("Failed: outer\ninner",
            UserErrorFormatter.Format("Failed: {0}", ex));
    }

    [Fact]
    public void Format_TreatsBracesInExceptionMessageAsLiteralText()
    {
        var ex = new InvalidOperationException("{0} not found");

        Assert.Equal("Could not load: {0} not found",
            UserErrorFormatter.Format("Could not load: {0}", ex));
    }

    [Fact]
    public void Describe_RejectsNull()
    {
        Assert.Throws<ArgumentNullException>(() => UserErrorFormatter.Describe(null!));
    }
}
