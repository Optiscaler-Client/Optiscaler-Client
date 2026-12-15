using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public sealed class ChecksumFileParserTests
{
    private const string Hash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    [Theory]
    [InlineData("*")]
    [InlineData("  ")]
    public void FindSha256_AcceptsBothSha256SumsSeparators(string separator)
        => Assert.Equal(Hash, ChecksumFileParser.FindSha256($"{Hash}{separator}dlssnr.exe\n", "dlssnr.exe"));

    [Fact]
    public void FindSha256_MatchesAssetNameIgnoringCaseAndCrLf()
        => Assert.Equal(Hash, ChecksumFileParser.FindSha256($"  {Hash} *DLSSNR.EXE\r\n", "dlssnr.exe"));

    [Fact]
    public void FindSha256_DoesNotUseAnUnrelatedAssetEndingWithTheRequestedName()
    {
        var text = $"{Hash} *evil-dlssnr.exe\n";
        Assert.Null(ChecksumFileParser.FindSha256(text, "dlssnr.exe"));
    }

    [Fact]
    public void FindSha256_ReturnsMalformedHashSoCallerFailsClosed()
    {
        // A truncated hash must reach the caller's comparison (which rejects the download),
        // not be dropped as "no published checksum" and silently skip verification.
        var text = $"not-a-hash *dlssnr.exe\n{new string('a', 63)} *other.exe\n{Hash} *good.exe\n";
        Assert.Equal("not-a-hash", ChecksumFileParser.FindSha256(text, "dlssnr.exe"));
        Assert.Equal(Hash, ChecksumFileParser.FindSha256(text, "good.exe"));
    }

    [Fact]
    public void FindSha256_ReturnsNullWhenNoLineNamesTheAsset()
        => Assert.Null(ChecksumFileParser.FindSha256($"{Hash} *other.exe\n", "dlssnr.exe"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void FindSha256_HandlesMissingInput(string? text)
        => Assert.Null(ChecksumFileParser.FindSha256(text, "dlssnr.exe"));
}
