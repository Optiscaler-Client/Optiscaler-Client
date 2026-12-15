using OptiscalerClient.Helpers;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

public class GpuSelectionHelperTests
{
    private static GpuInfo Gpu(GpuVendor vendor, string name) => new() { Vendor = vendor, Name = name };

    private sealed class FakeGpuService : IGpuDetectionService
    {
        public GpuInfo[] Gpus { get; init; } = [];
        public GpuInfo? Discrete { get; init; }
        public GpuInfo? Primary { get; init; }

        public GpuInfo[] DetectGPUs() => Gpus;
        public GpuInfo? GetPrimaryGPU() => Primary;
        public GpuInfo? GetDiscreteGPU() => Discrete;
        public bool HasGPU(GpuVendor vendor) => Gpus.Any(g => g.Vendor == vendor);
        public string GetGPUDescription() => string.Join(", ", Gpus.Select(g => g.Name));
    }

    [Fact]
    public void BuildGpuId_CombinesVendorAndName()
        => Assert.Equal("AMD|RX 6900 XT", GpuSelectionHelper.BuildGpuId(Gpu(GpuVendor.AMD, "RX 6900 XT")));

    [Fact]
    public void GetPreferredGpu_HonorsSavedIdIgnoringCase()
    {
        var amd = Gpu(GpuVendor.AMD, "AMD Radeon RX 6900 XT");
        var nvidia = Gpu(GpuVendor.NVIDIA, "NVIDIA GeForce RTX 4080");
        // Discrete points at the other GPU so this assertion can only pass through the saved-ID path.
        var service = new FakeGpuService { Gpus = [amd, nvidia], Discrete = amd };

        Assert.Same(nvidia, GpuSelectionHelper.GetPreferredGpu(service, "nvidia|nvidia geforce rtx 4080"));
    }

    [Fact]
    public void GetPreferredGpu_FallsBackToDiscreteThenPrimaryThenFirstGpu()
    {
        var first = Gpu(GpuVendor.Intel, "Intel UHD Graphics");
        var primary = Gpu(GpuVendor.AMD, "AMD Radeon Graphics");
        var discrete = Gpu(GpuVendor.NVIDIA, "NVIDIA GeForce RTX 4070");

        Assert.Same(discrete, GpuSelectionHelper.GetPreferredGpu(
            new FakeGpuService { Gpus = [first, primary, discrete], Discrete = discrete }, "missing|gpu"));
        Assert.Same(primary, GpuSelectionHelper.GetPreferredGpu(
            new FakeGpuService { Gpus = [first, primary], Primary = primary }, null));
        Assert.Same(first, GpuSelectionHelper.GetPreferredGpu(
            new FakeGpuService { Gpus = [first] }, null));
    }

    [Fact]
    public void GetPreferredGpu_ReturnsNullWithoutAnyGpuOrService()
    {
        Assert.Null(GpuSelectionHelper.GetPreferredGpu(null, null));
        Assert.Null(GpuSelectionHelper.GetPreferredGpu(new FakeGpuService(), "any|gpu"));
    }

    [Theory]
    [InlineData("AMD Radeon RX 6900 XT", true, false, false, true)]
    [InlineData("AMD Radeon RX 7900 XTX", false, true, false, true)]
    [InlineData("Radeon AI PRO R9700", false, false, true, true)]
    [InlineData("AMD Custom GPU 0405", true, false, false, false)]
    [InlineData("AMD Custom GPU 0932", true, false, false, false)]
    [InlineData("AMD Radeon 660M", true, false, false, false)]
    [InlineData("AMD Radeon RX 660M", true, false, false, true)]
    [InlineData("AMD Radeon RX 580", false, false, false, false)]
    public void AmdGenerationAndFsr4SdkInt8_DetectExpectedCards(
        string name, bool rdna2, bool rdna3, bool rdna4, bool sdkInt8)
    {
        var gpu = Gpu(GpuVendor.AMD, name);

        Assert.Equal(rdna2, GpuSelectionHelper.IsRdna2(gpu));
        Assert.Equal(rdna3, GpuSelectionHelper.IsRdna3(gpu));
        Assert.Equal(rdna4, GpuSelectionHelper.IsRdna4(gpu));
        Assert.Equal(rdna3 || rdna4, GpuSelectionHelper.IsRdna3OrRdna4(gpu));
        Assert.Equal(sdkInt8, GpuSelectionHelper.SupportsFsr4SdkInt8(gpu));
    }

    [Fact]
    public void AmdGenerationPredicates_HandleMissingAndNonAmdGpus()
    {
        GpuInfo? missing = null;
        var nvidia = Gpu(GpuVendor.NVIDIA, "NVIDIA GeForce RTX 4080");

        Assert.False(GpuSelectionHelper.IsRdna2(missing));
        Assert.False(GpuSelectionHelper.IsRdna3(missing));
        Assert.False(GpuSelectionHelper.IsRdna4(missing));
        Assert.False(GpuSelectionHelper.IsRdna3OrRdna4(missing));
        Assert.False(GpuSelectionHelper.SupportsFsr4SdkInt8(missing));
        Assert.False(GpuSelectionHelper.SupportsFsr4SdkInt8(nvidia));
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 5090", true)]
    [InlineData("NVIDIA GeForce RTX 5060 Ti Laptop", true)]
    [InlineData("NVIDIA RTX 5000 Ada Generation", false)]
    [InlineData("AMD Radeon RX 9070 XT", false)]
    public void IsBlackwell_MatchesOnlyGeForce50Series(string name, bool expected)
        => Assert.Equal(expected, GpuSelectionHelper.IsBlackwell(Gpu(GpuVendor.NVIDIA, name)));

    [Fact]
    public void IsBlackwell_RequiresNvidiaVendor()
    {
        // Name matches the RTX 50 regex, so only the vendor guard can make this false.
        Assert.False(GpuSelectionHelper.IsBlackwell(Gpu(GpuVendor.AMD, "NVIDIA GeForce RTX 5090")));
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 2060", true, false, true)]
    [InlineData("NVIDIA GeForce RTX 3080", false, true, true)]
    [InlineData("NVIDIA GeForce RTX 2050 Laptop", false, true, true)]
    [InlineData("NVIDIA RTX A6000", false, true, true)]
    [InlineData("NVIDIA GeForce RTX 4070", false, false, false)]
    [InlineData("NVIDIA GeForce GTX 1650", false, false, false)]
    [InlineData("NVIDIA RTX 4000 Ada Generation", false, false, false)]
    [InlineData("AMD Radeon RX 6900 XT", false, false, false)]
    public void TuringAmpereAndDlssgSm86_MatchExpectedCards(
        string name, bool turing, bool ampere, bool dlssgSm86)
    {
        var gpu = Gpu(GpuVendor.NVIDIA, name);

        Assert.Equal(turing, GpuSelectionHelper.IsTuringRtx(gpu));
        Assert.Equal(ampere, GpuSelectionHelper.IsAmpere(gpu));
        Assert.Equal(dlssgSm86, GpuSelectionHelper.IsDlssgSm86Capable(gpu));
    }

    [Fact]
    public void ShouldRefreshCache_ExpiresAfterLifetimeOrOnClockSkew()
    {
        var cachedAt = new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc);
        var lifetime = TimeSpan.FromMinutes(5);

        // A never-populated cache must probe immediately (both detection services start empty,
        // and Windows' registry-VRAM cache used to stay empty for the whole session on failure).
        var cases = new (TimeSpan Age, bool Expected)[]
        {
            (TimeSpan.Zero, false),
            (TimeSpan.FromMinutes(4), false),
            (TimeSpan.FromMinutes(5) - TimeSpan.FromSeconds(1), false),
            (TimeSpan.FromMinutes(5), true),
            (TimeSpan.FromMinutes(30), true),
            (TimeSpan.FromSeconds(-1), true)
        };

        foreach (var (Age, Expected) in cases)
            Assert.Equal(Expected,
                GpuSelectionHelper.ShouldRefreshCache(cachedAt, cachedAt + Age, lifetime));

        Assert.True(GpuSelectionHelper.ShouldRefreshCache(default, cachedAt, lifetime));
    }
}
