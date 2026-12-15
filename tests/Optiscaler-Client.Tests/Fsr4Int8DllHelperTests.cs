using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class Fsr4Int8DllHelperTests
{
    [Theory]
    [InlineData("amd_fidelityfx_upscaler_dx12.dll", "Upscaler")]
    [InlineData("amdxcffx64.dll", "Upscaler")]
    [InlineData("AMDXCFFX64.DLL", "Upscaler")]
    [InlineData("amd_fidelityfx_radiancecache_dx12.dll", "Radiance Cache")]
    [InlineData("amd_fidelityfx_loader_dx12.dll", "Loader")]
    [InlineData("amd_fidelityfx_framegeneration_dx12.dll", "Frame Generation")]
    [InlineData("amd_fidelityfx_denoiser_dx12.dll", "Denoiser")]
    [InlineData("custom.dll", "custom.dll")]
    public void GetEffectDisplayName_MapsKnownFilesAndPassesUnknownThrough(string fileName, string expected)
        => Assert.Equal(expected, Fsr4Int8DllHelper.GetEffectDisplayName(fileName));

    [Theory]
    [InlineData("amd_fidelityfx_upscaler_dx12.dll", "Upscaler")]
    [InlineData("amdxcffx64.dll", "Upscaler")]
    [InlineData("AMDXCFFX64.DLL", "Upscaler")]
    [InlineData("amd_fidelityfx_loader_dx12.dll", "Loader")]
    [InlineData("amd_fidelityfx_framegeneration_dx12.dll", "FrameGeneration")]
    [InlineData("amd_fidelityfx_denoiser_dx12.dll", "Denoiser")]
    [InlineData("amd_fidelityfx_radiancecache_dx12.dll", "RadianceCache")]
    // The RDNA2 companion is deliberately not a "known package file" and keeps its own key.
    [InlineData("amdxc64.dll", "amdxc64.dll")]
    public void GetLogicalKey_MapsPersistedSwapSlots(string fileName, string expected)
        => Assert.Equal(expected, Fsr4Int8DllHelper.GetLogicalKey(fileName));

    [Fact]
    public void LogicalKeysAndKnownFileNames_MatchTheirDocumentedContracts()
    {
        Assert.Equal(
            new[] { "Upscaler", "Loader", "FrameGeneration", "Denoiser", "RadianceCache" },
            Fsr4Int8DllHelper.LogicalFileKeys);
        Assert.Equal("Frame Generation", Fsr4Int8DllHelper.GetLogicalKeyDisplayName("FrameGeneration"));
        Assert.Equal("Radiance Cache", Fsr4Int8DllHelper.GetLogicalKeyDisplayName("RadianceCache"));
        Assert.Equal("Upscaler", Fsr4Int8DllHelper.GetLogicalKeyDisplayName("Upscaler"));
        Assert.Equal("Custom", Fsr4Int8DllHelper.GetLogicalKeyDisplayName("Custom"));

        Assert.Equal(new[]
        {
            Fsr4Int8DllHelper.LegacyFileName, Fsr4Int8DllHelper.CurrentFileName,
            Fsr4Int8DllHelper.RadianceCacheFileName, Fsr4Int8DllHelper.LoaderFileName,
            Fsr4Int8DllHelper.FrameGenerationFileName, Fsr4Int8DllHelper.DenoiserFileName
        }, Fsr4Int8DllHelper.KnownFileNames);
        Assert.Equal(new[]
        {
            Fsr4Int8DllHelper.LegacyFileName, Fsr4Int8DllHelper.CurrentFileName,
            Fsr4Int8DllHelper.RadianceCacheFileName, Fsr4Int8DllHelper.LoaderFileName,
            Fsr4Int8DllHelper.FrameGenerationFileName, Fsr4Int8DllHelper.DenoiserFileName,
            Fsr4Int8DllHelper.CustomRdna2FileName
        }, Fsr4Int8DllHelper.SwapTargetFileNames);

        Assert.True(Fsr4Int8DllHelper.IsKnownFileName("AMDXCFFX64.DLL"));
        Assert.False(Fsr4Int8DllHelper.IsKnownFileName(Fsr4Int8DllHelper.MonolithicFileName));
        Assert.False(Fsr4Int8DllHelper.IsKnownFileName(Fsr4Int8DllHelper.CustomRdna2FileName));
        Assert.False(Fsr4Int8DllHelper.IsKnownFileName("custom.dll"));
    }

    [Theory]
    [InlineData("fsr_4.1.2", "FSR 4.1.2")]
    [InlineData("fsr4.1.2", "FSR 4.1.2")]
    [InlineData("4_1_2", "4 1 2")]
    public void FormatVersionLabel_ExpandsTagSeparators(string version, string expected)
        => Assert.Equal(expected, Fsr4Int8DllHelper.FormatVersionLabel(version));

    [Fact]
    public void FormatDisplayLabel_TruncatesBuildNumberUnlessSiblingsCollide()
    {
        Assert.Equal("4.1.1", Fsr4Int8DllHelper.FormatDisplayLabel("4.1.1.2740", new[] { "4.0.3" }));
        Assert.Equal("4.1.1.2740", Fsr4Int8DllHelper.FormatDisplayLabel("4.1.1.2740", new[] { "4.1.1.1234" }));
        Assert.Equal("4.1.1.2740", Fsr4Int8DllHelper.FormatDisplayLabel("4.1.1.2740", new[] { "4.1.1" }));
        Assert.Equal("4.1.1.2740", Fsr4Int8DllHelper.FormatDisplayLabel(
            "4.1.1.2740", new[] { "4.1.1.1234", "4.1.1.9999" }));
        Assert.Equal("4.1.1", Fsr4Int8DllHelper.FormatDisplayLabel("4.1.1.2740.9", new[] { "4.0.3" }));
        Assert.Equal("4.1.1.2740.9", Fsr4Int8DllHelper.FormatDisplayLabel(
            "4.1.1.2740.9", new[] { "4.1.1.1234.8" }));
        Assert.Equal("4.2.0", Fsr4Int8DllHelper.FormatDisplayLabel("4.2.0", new[] { "4.2.0" }));
    }

    [Fact]
    public void FilterCandidatesByDefaultKeys_EmptySelectionKeepsEveryCandidate()
    {
        var candidates = Candidates();

        Assert.Same(candidates, Fsr4Int8DllHelper.FilterCandidatesByDefaultKeys(candidates, Array.Empty<string>()));
        Assert.Equal(3, Fsr4Int8DllHelper.FilterCandidatesByDefaultKeys(candidates, new[] { "Upscaler", "Denoiser" }).Count);
    }

    [Fact]
    public void FilterCandidatesByDefaultKeys_UpscalerAlsoKeepsMonolithicLoaderTarget()
    {
        var candidates = Fsr4Int8DllHelper.FilterCandidatesByDefaultKeys(Candidates(), new[] { "upscaler" });

        Assert.Equal(2, candidates.Count);
        Assert.Contains(candidates, c => c.SourceContentPath.EndsWith(Fsr4Int8DllHelper.CurrentFileName));
        Assert.Contains(candidates, c => c.SourceContentPath.EndsWith(Fsr4Int8DllHelper.LoaderFileName));
        Assert.DoesNotContain(candidates, c => c.SourceContentPath.EndsWith(Fsr4Int8DllHelper.DenoiserFileName));
    }

    [Fact]
    public void FilterCandidatesByDefaultKeys_SelectsOnlyMatchingLogicalSlot()
    {
        var candidates = Fsr4Int8DllHelper.FilterCandidatesByDefaultKeys(Candidates(), new[] { "Loader" });

        var candidate = Assert.Single(candidates);
        Assert.EndsWith(Fsr4Int8DllHelper.LoaderFileName, candidate.SourceContentPath);

        Assert.Empty(Fsr4Int8DllHelper.FilterCandidatesByDefaultKeys(Candidates(), new[] { "RadianceCache" }));
    }

    private static List<(string TargetPath, string SourceContentPath)> Candidates()
    {
        const string gameDir = "/game";
        const string cacheDir = "/cache",
            upscaler = Fsr4Int8DllHelper.CurrentFileName,
            loader = Fsr4Int8DllHelper.LoaderFileName,
            denoiser = Fsr4Int8DllHelper.DenoiserFileName;

        return new List<(string TargetPath, string SourceContentPath)>
        {
            (Path.Combine(gameDir, upscaler), Path.Combine(cacheDir, upscaler)),
            // A loader copied over the monolithic name follows the Upscaler choice.
            (Path.Combine(gameDir, Fsr4Int8DllHelper.MonolithicFileName), Path.Combine(cacheDir, loader)),
            (Path.Combine(gameDir, denoiser), Path.Combine(cacheDir, denoiser))
        };
    }
}
