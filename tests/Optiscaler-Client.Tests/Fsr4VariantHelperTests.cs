// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

public class Fsr4VariantHelperTests
{
    private static GpuInfo Gpu(GpuVendor vendor, string name) => new() { Vendor = vendor, Name = name };

    [Theory]
    [InlineData("FSR_4.1.2_SDK_INT8", true)]
    [InlineData("fsr_4.1.2_sdk_int8", true)]
    [InlineData("FSR_4.1.2", false)]
    [InlineData("FSR_4.1.2FP8", false)]
    public void IsSdkInt8Extras_MatchesOnlyTheSuffix(string version, bool expected)
        => Assert.Equal(expected, Fsr4VariantHelper.IsSdkInt8Extras(version));

    [Fact]
    public void GetExtrasSourceTag_StripsOnlyTheSyntheticSuffix()
    {
        Assert.Equal("FSR_4.1.2", Fsr4VariantHelper.GetExtrasSourceTag("FSR_4.1.2_SDK_INT8"));
        Assert.Equal("FSR_4.1.2", Fsr4VariantHelper.GetExtrasSourceTag("FSR_4.1.2"));
    }

    [Theory]
    [InlineData(null, Fsr4DllVariant.Int8)]
    [InlineData("", Fsr4DllVariant.Int8)]
    [InlineData("Extras", Fsr4DllVariant.Int8)]
    [InlineData("Extras_FP8", Fsr4DllVariant.Fp8)]
    [InlineData("extras_fp8_sdk_int8", Fsr4DllVariant.Fp8)]
    public void InferFsr4DllVariant_LegacyPackagesStayInt8(string? source, Fsr4DllVariant expected)
        => Assert.Equal(expected, Fsr4VariantHelper.InferFsr4DllVariant(source));

    [Fact]
    public void UsesLegacyFsr4Int8Fallback_OnlyForLeakedInt8Builds()
    {
        Assert.True(Fsr4VariantHelper.UsesLegacyFsr4Int8Fallback("FSR_4.0.2c", Fsr4DllVariant.Int8));
        Assert.False(Fsr4VariantHelper.UsesLegacyFsr4Int8Fallback("FSR_4.1.2_SDK_INT8", Fsr4DllVariant.Int8));
        Assert.False(Fsr4VariantHelper.UsesLegacyFsr4Int8Fallback("FSR_4.1.2", Fsr4DllVariant.Fp8));
    }

    [Fact]
    public void GetDefaultExtrasVariant_LatestStaysInTheSavedVariantTab()
    {
        Assert.Equal(Fsr4DllVariant.Fp8, Fsr4VariantHelper.GetDefaultExtrasVariant(
            Fsr4VariantHelper.LatestAvailableTag, Fsr4DllVariant.Fp8, _ => Fsr4DllVariant.Int8));
        Assert.Equal(Fsr4DllVariant.Int8, Fsr4VariantHelper.GetDefaultExtrasVariant(
            Fsr4VariantHelper.LatestAvailableTag, null, _ => Fsr4DllVariant.Fp8));
        Assert.Equal(Fsr4DllVariant.Fp8, Fsr4VariantHelper.GetDefaultExtrasVariant(
            "FSR_4.1.2_FP8", Fsr4DllVariant.Int8, _ => Fsr4DllVariant.Fp8));
    }

    [Fact]
    public void GetLatestExtrasVersion_SkipsSdkInt8WhenGpuCannotRunIt()
    {
        string[] versions = ["FSR_4.1.2_SDK_INT8", "FSR_4.1.0"];

        Assert.Equal("FSR_4.1.2_SDK_INT8", Fsr4VariantHelper.GetLatestExtrasVersion(
            versions, Gpu(GpuVendor.AMD, "AMD Radeon RX 7900 XTX")));
        Assert.Equal("FSR_4.1.0", Fsr4VariantHelper.GetLatestExtrasVersion(
            versions, Gpu(GpuVendor.AMD, "AMD Radeon RX 580")));
        Assert.Equal("FSR_4.1.0", Fsr4VariantHelper.GetLatestExtrasVersion(versions, null));
    }

    [Fact]
    public void GetAutomaticExtrasVersion_UsesTestedBuildOnRdna2WithoutSdkInt8()
    {
        string[] usableOnRdna3 = ["FSR_4.1.2_SDK_INT8", "FSR_4.1.0"];
        string[] unsupportedOnRdna2 = ["FSR_4.1.2", "FSR_4.1.0"];
        var rdna3 = Gpu(GpuVendor.AMD, "AMD Radeon RX 7900 XTX");
        var rdna2 = Gpu(GpuVendor.AMD, "AMD Custom GPU 0932");

        Assert.Equal("FSR_4.1.2_SDK_INT8", Fsr4VariantHelper.GetAutomaticExtrasVersion(
            usableOnRdna3, rdna3, isRdna2: false, "FSR_4.0.2c"));
        Assert.Equal("FSR_4.0.2c", Fsr4VariantHelper.GetAutomaticExtrasVersion(
            unsupportedOnRdna2, rdna2, isRdna2: true, "FSR_4.0.2c"));
        // A usable SDK INT8 build is kept even when the isRdna2 flag is set.
        Assert.Equal("FSR_4.1.2_SDK_INT8", Fsr4VariantHelper.GetAutomaticExtrasVersion(
            usableOnRdna3, rdna3, isRdna2: true, "FSR_4.0.2c"));
        Assert.Null(Fsr4VariantHelper.GetAutomaticExtrasVersion([], rdna2, isRdna2: true, null));
    }
}
