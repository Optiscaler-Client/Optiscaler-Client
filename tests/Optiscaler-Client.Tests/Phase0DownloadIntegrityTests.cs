using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>Phase 0: one shared integrity implementation for download verification, plus the
/// pure release-metadata lookup that decides whether a published checksum is available at all.</summary>
public sealed class Phase0DownloadIntegrityTests : IDisposable
{
    private const string AbcHash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
    private const string AssetUrl = "https://github.com/example/repo/releases/download/v1/OptiScaler.zip";

    private readonly string _dir = Path.Combine(
        Path.GetTempPath(), "optic-phase0-integrity-" + Guid.NewGuid().ToString("N"));
    private readonly string _file;

    public Phase0DownloadIntegrityTests()
    {
        Directory.CreateDirectory(_dir);
        _file = Path.Combine(_dir, "payload.dll");
        File.WriteAllText(_file, "abc");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void VerifyHash_AcceptsMatchingHashIgnoringCase()
        => Assert.True(DownloadIntegrity.VerifyHash(_file, AbcHash.ToUpperInvariant()).IsValid);

    [Fact]
    public void VerifyHash_RejectsDifferentHashAndReportsSize()
    {
        var result = DownloadIntegrity.VerifyHash(_file, new string('0', 64));
        Assert.Equal(IntegrityFailure.HashMismatch, result.Failure);
        Assert.Equal(3, result.ActualSize);
    }

    [Fact]
    public void VerifyHash_ReportsMissingFileAsReadError()
    {
        var result = DownloadIntegrity.VerifyHash(Path.Combine(_dir, "missing.dll"), AbcHash);
        Assert.Equal(IntegrityFailure.ReadError, result.Failure);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void FindPublishedChecksum_ReadsSizeAndDigestForMatchingAsset()
    {
        var json = $$"""
            {"tag_name":"v1","assets":[
              {"name":"other.zip","browser_download_url":"https://example.test/other.zip","size":99,"digest":"sha256:{{new string('1', 64)}}"},
              {"name":"OptiScaler.zip","browser_download_url":"{{AssetUrl}}","size":3,"digest":"sha256:{{AbcHash}}"}
            ]}
            """;

        var checksum = DownloadIntegrity.FindPublishedChecksum(json, AssetUrl);

        Assert.True(checksum.HasChecksum);
        Assert.Equal(3, checksum.Size);
        Assert.Equal(AbcHash, checksum.Sha256);
        Assert.True(DownloadIntegrity.VerifySizeAndHash(_file, checksum.Size!.Value, checksum.Sha256!).IsValid);
    }

    [Fact]
    public void FindPublishedChecksum_WorksOnReleaseListResponses()
    {
        var json = $$"""
            [{"tag_name":"v0","assets":[{"name":"OptiScaler.zip","browser_download_url":"https://example.test/old.zip","size":1}]},
             {"tag_name":"v1","assets":[{"name":"OptiScaler.zip","browser_download_url":"{{AssetUrl}}","size":3,"digest":"sha256:{{AbcHash}}"}]}]
            """;

        var checksum = DownloadIntegrity.FindPublishedChecksum(json, AssetUrl);

        Assert.Equal(3, checksum.Size);
        Assert.Equal(AbcHash, checksum.Sha256);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"assets\":[{\"name\":\"OptiScaler.zip\",\"browser_download_url\":\"https://example.test/other.zip\",\"size\":3,\"digest\":\"sha256:abc\"}]}")]
    public void FindPublishedChecksum_ReturnsNoneWhenNoMatchingChecksumExists(string json)
    {
        var checksum = DownloadIntegrity.FindPublishedChecksum(json, AssetUrl);
        Assert.False(checksum.HasChecksum);
        Assert.Null(checksum.Size);
    }

    [Fact]
    public void FindChecksumSidecar_MatchesDedicatedAndGenericSidecars()
    {
        var json = $$"""
            {"assets":[
              {"name":"OptiScaler.zip","browser_download_url":"{{AssetUrl}}","size":3},
              {"name":"OptiScaler.zip.sha256","browser_download_url":"https://example.test/OptiScaler.zip.sha256"},
              {"name":"SHA256SUMS.txt","browser_download_url":"https://example.test/SHA256SUMS.txt"}
            ]}
            """;

        var sidecar = DownloadIntegrity.FindChecksumSidecar(json, AssetUrl);

        Assert.NotNull(sidecar);
        Assert.Equal("OptiScaler.zip", sidecar!.Value.AssetName);
        Assert.Equal("https://example.test/OptiScaler.zip.sha256", sidecar.Value.Url);
        Assert.Equal(AbcHash, ChecksumFileParser.FindSha256($"{AbcHash}  OptiScaler.zip", sidecar.Value.AssetName));
    }

    [Fact]
    public void FindAssetSha256_ReadsDigestForMatchingAsset()
    {
        var json = $$"""
            {"assets":[
              {"name":"OptiScaler.zip","browser_download_url":"{{AssetUrl}}","digest":"sha256:{{AbcHash}}"},
              {"name":"other.zip","browser_download_url":"https://example.test/other.zip","digest":"sha256:{{new string('1', 64)}}"}
            ]}
            """;
        using var doc = System.Text.Json.JsonDocument.Parse(json);

        Assert.Equal(AbcHash, GitHubReleaseParser.FindAssetSha256(doc.RootElement, AssetUrl));
        Assert.Null(GitHubReleaseParser.FindAssetSha256(doc.RootElement, "https://example.test/missing.zip"));
    }

    [Fact]
    public void FindAssetSha256_ReturnsNullForNonSha256OrMissingDigest()
    {
        var json = """
            {"assets":[
              {"name":"a.zip","browser_download_url":"https://example.test/a.zip","digest":"sha512:abcd"},
              {"name":"b.zip","browser_download_url":"https://example.test/b.zip"}
            ]}
            """;
        using var doc = System.Text.Json.JsonDocument.Parse(json);

        Assert.Null(GitHubReleaseParser.FindAssetSha256(doc.RootElement, "https://example.test/a.zip"));
        Assert.Null(GitHubReleaseParser.FindAssetSha256(doc.RootElement, "https://example.test/b.zip"));
    }

    [Fact]
    public void FindChecksumSidecar_ReturnsNullWhenNothingPublished()
    {
        var json = $$"""{"assets":[{"name":"OptiScaler.zip","browser_download_url":"{{AssetUrl}}"}]}""";
        Assert.Null(DownloadIntegrity.FindChecksumSidecar(json, AssetUrl));
    }
}
