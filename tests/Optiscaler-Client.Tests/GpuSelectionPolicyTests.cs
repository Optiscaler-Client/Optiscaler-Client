using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

public class GpuSelectionPolicyTests
{
    private const ulong GiB = 1024UL * 1024 * 1024;

    private static GpuInfo Gpu(GpuVendor vendor, string name, double memoryGb = 0) => new()
    {
        Vendor = vendor,
        Name = name,
        VideoMemoryBytes = (ulong)(memoryGb * GiB)
    };

    [Fact]
    public void SelectPrimary_ReturnsFirstGpuOrNull()
    {
        Assert.Null(GpuSelectionPolicy.SelectPrimary([]));

        var first = Gpu(GpuVendor.Intel, "Intel UHD Graphics");
        var second = Gpu(GpuVendor.NVIDIA, "NVIDIA GeForce RTX 4080", 16);
        Assert.Same(first, GpuSelectionPolicy.SelectPrimary([first, second]));
    }

    [Fact]
    public void SelectDiscrete_FallsBackToPrimaryWhenNoCardExceedsTwoGiB()
    {
        var integrated = Gpu(GpuVendor.Intel, "Intel Arc Graphics", 2);
        var nvidia = Gpu(GpuVendor.NVIDIA, "NVIDIA GeForce RTX 4060", 2);

        Assert.Same(integrated, GpuSelectionPolicy.SelectDiscrete([integrated, nvidia]));
        Assert.Null(GpuSelectionPolicy.SelectDiscrete([]));
    }

    [Fact]
    public void SelectDiscrete_PrefersNvidiaThenAmdThenIntel()
    {
        var intel = Gpu(GpuVendor.Intel, "Intel Arc A770", 16);
        var amd = Gpu(GpuVendor.AMD, "AMD Radeon RX 7800 XT", 16);
        var nvidia = Gpu(GpuVendor.NVIDIA, "NVIDIA GeForce RTX 4070", 12);

        Assert.Same(nvidia, GpuSelectionPolicy.SelectDiscrete([intel, amd, nvidia]));
        Assert.Same(amd, GpuSelectionPolicy.SelectDiscrete([intel, amd]));
        Assert.Same(intel, GpuSelectionPolicy.SelectDiscrete([intel]));
    }

    [Fact]
    public void SelectDiscrete_KeepsFirstDiscreteGpuWhenVendorsAreUnknown()
    {
        var unknown = Gpu(GpuVendor.Unknown, "VGA compatible controller", 8);
        var other = Gpu(GpuVendor.Unknown, "Second adapter", 8);

        Assert.Same(unknown, GpuSelectionPolicy.SelectDiscrete([unknown, other]));
    }

    [Fact]
    public void HasVendor_MatchesAnyDetectedGpu()
    {
        GpuInfo[] gpus = [Gpu(GpuVendor.Intel, "Intel UHD Graphics"), Gpu(GpuVendor.AMD, "AMD Radeon RX 7800 XT", 16)];

        Assert.True(GpuSelectionPolicy.HasVendor(gpus, GpuVendor.Intel));
        Assert.True(GpuSelectionPolicy.HasVendor(gpus, GpuVendor.AMD));
        Assert.False(GpuSelectionPolicy.HasVendor(gpus, GpuVendor.NVIDIA));
    }

    [Fact]
    public void Describe_HandlesEmptySingleAndMultipleGpuSetups()
    {
        var integrated = Gpu(GpuVendor.Intel, "Intel UHD Graphics");
        var amd = Gpu(GpuVendor.AMD, "AMD Radeon RX 7900 XTX", 24);
        var nvidia = Gpu(GpuVendor.NVIDIA, "NVIDIA GeForce RTX 4090", 24);

        Assert.Equal("No GPU detected", GpuSelectionPolicy.Describe([]));
        Assert.Equal("🟢 NVIDIA GeForce RTX 4090", GpuSelectionPolicy.Describe([nvidia]));
        Assert.Equal("🟢 NVIDIA GeForce RTX 4090 (+2 more)",
            GpuSelectionPolicy.Describe([integrated, amd, nvidia]));
        Assert.Equal("🔴 AMD Radeon RX 7900 XTX (+2 more)",
            GpuSelectionPolicy.Describe([integrated, amd, Gpu(GpuVendor.Intel, "Intel Iris Xe")]));
        // With no card above 2 GB the first GPU is the fallback "discrete" choice, matching
        // the previous per-service behaviour.
        Assert.Equal("🔵 Intel UHD Graphics (+1 more)",
            GpuSelectionPolicy.Describe([integrated, Gpu(GpuVendor.Intel, "Intel Iris Xe")]));
    }

    [Theory]
    [InlineData(GpuVendor.NVIDIA, "🟢")]
    [InlineData(GpuVendor.AMD, "🔴")]
    [InlineData(GpuVendor.Intel, "🔵")]
    [InlineData(GpuVendor.Unknown, "⚪")]
    public void VendorIcon_MapsEachVendor(GpuVendor vendor, string expected)
        => Assert.Equal(expected, GpuSelectionPolicy.VendorIcon(vendor));
}
