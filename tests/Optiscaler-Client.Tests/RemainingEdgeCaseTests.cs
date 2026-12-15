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

using System;
using System.Globalization;
using System.IO;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>Last-mile branches left after the main safety suites: malformed inputs, caches and enums.</summary>
[Collection("CachedIniProbe")] // shares the static ComponentManagementService.CacheRootOverride
public sealed class RemainingEdgeCaseTests : IDisposable
{
    private readonly TempDirectoryFixture _fixture = new("edge");
    private string _tempDir => _fixture.Root;

    public void Dispose()
    {
        ComponentManagementService.CacheRootOverride = null;
        _fixture.Dispose();
    }

    [Fact]
    public void GameDirectorySlugHelper_InvalidPathFallsBackAndRootPathGetsGenericSlug()
    {
        var invalid = GameDirectorySlugHelper.ComputeGameSlug("bad\0path");
        Assert.False(string.IsNullOrWhiteSpace(invalid));
        Assert.Contains("_", invalid);

        var root = GameDirectorySlugHelper.ComputeGameSlug("/");
        Assert.StartsWith("game_", root);
    }

    [Theory]
    [InlineData("1_2", "1", 1)]      // numeric prefix before a non-numeric segment character
    [InlineData("1..2", "1.0.2", -1)] // empty segment maps to zero, then ordinal tiebreak
    public void VersionComparer_ToleratesMalformedNumericSegments(string odd, string normalized, int expectedSign)
    {
        Assert.Equal(expectedSign, Math.Sign(VersionComparer.Instance.Compare(odd, normalized)));
    }

    [Fact]
    public void SafePath_ResolveUnderRootRejectsWhitespace()
    {
        Assert.Throws<ArgumentException>(() => SafePath.ResolveUnderRoot(_tempDir, "   "));
    }

    [Fact]
    public void GpuInfo_VideoMemoryGbUsesBinaryUnits()
    {
        var separator = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
        Assert.Equal($"8{separator}0 GB", new GpuInfo { VideoMemoryBytes = 8UL * 1024 * 1024 * 1024 }.VideoMemoryGB);
    }

    [Fact]
    public void Eglv2CacheParsers_IgnoreWrongItemKindsAndMalformedJson()
    {
        Assert.Empty(Eglv2ManifestHelper.ParseLibraryCache("{\"items\":{}}"));
        Assert.Empty(Eglv2ManifestHelper.ParseLibraryCache("{"));
        Assert.Empty(Eglv2ManifestHelper.ParseCatalogCache("{\"items\":[]}"));
        Assert.Empty(Eglv2ManifestHelper.ParseCatalogCache("{"));
    }

    [Fact]
    public void DetectCapabilities_UsesCachedResultUntilTheDirectoryChanges()
    {
        var gameDir = Path.Combine(_tempDir, "cached-game");
        Directory.CreateDirectory(gameDir);
        File.WriteAllText(Path.Combine(gameDir, "sl.common.dll"), "native");
        var service = new FrameGenerationConfigurationService();
        var game = new Game { Name = "Cached", InstallPath = gameDir };

        Assert.True(service.DetectCapabilities(game).HasStreamline);

        // Bump a Steam script relative to the stamp that was actually cached. Re-stamping the
        // directory itself is unreliable on Windows: the following file write restores its mtime
        // to "now", which can be the same clock tick as the cached stamp and leave the cache hit.
        // GetDirectoryLastWriteTimeUtc also folds in *.vdf mtimes, so this always invalidates.
        var cachedStamp = Directory.GetLastWriteTimeUtc(gameDir);
        var script = Path.Combine(gameDir, "install.vdf");
        File.WriteAllText(script, "install script, no flags");
        File.SetLastWriteTimeUtc(script, cachedStamp.AddMinutes(1));
        File.WriteAllText(Path.Combine(gameDir, "nvngx_dlssg.dll"), "native");
        Assert.True(service.DetectCapabilities(game).HasNativeDlssG);
    }

    [Theory]
    [InlineData(GpuVendor.NVIDIA, "NVIDIA RTX 5080", true)]
    [InlineData(GpuVendor.AMD, "AMD Radeon RX 7800 XT", true)]
    [InlineData(GpuVendor.Intel, "Intel Arc A770", true)]
    [InlineData(GpuVendor.Unknown, "Unknown", false)]
    public void DetectCapabilities_DynamicMfgSupportFollowsGpuVendor(GpuVendor vendor, string name, bool expected)
    {
        var capabilities = new FrameGenerationConfigurationService().DetectCapabilities(
            new Game { Name = "GPU", InstallPath = Path.Combine(_tempDir, "no-game") },
            new GpuInfo { Vendor = vendor, Name = name });

        Assert.Equal(expected, capabilities.SupportsDynamicMfg);
    }

    [Fact]
    public void UsesNightlyFrameGenerationSchema_FallsBackToVersionRuleWhenReleaseIsNotCached()
    {
        // No OptiScaler.ini under the empty cache: the private probe reports false, so the public
        // API must fall back to the version-number rule instead of claiming an unknown schema.
        ComponentManagementService.CacheRootOverride = _tempDir;

        Assert.False(FrameGenerationConfigurationService.UsesNightlyFrameGenerationSchema("0.9.6"));
        Assert.True(FrameGenerationConfigurationService.UsesNightlyFrameGenerationSchema("0.10.0"));
    }
}
