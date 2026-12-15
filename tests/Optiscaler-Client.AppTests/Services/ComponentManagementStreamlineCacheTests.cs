using FluentAssertions;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Coverage for the local Streamline SDK cache helpers.
///
/// These decide whether an install can proceed offline. When the startup release fetch fails
/// (GitHub rate-limits anonymous requests), the locally cached versions are the only thing left
/// to install from and the only thing the version picker can list — so <c>sl.common.dll</c>
/// presence, the legacy "v"-prefixed directory migration, and newest-first ordering all have to
/// be right or a perfectly usable cached SDK looks like no SDK at all.
///
/// The service resolves its own cache root under %APPDATA%, so these tests write version
/// directories that no real release will ever use and delete them in Dispose. Assertions are
/// written against those versions only, never against the full contents of the cache.
/// </summary>
[Trait("OS", "Shared")]
public sealed class ComponentManagementStreamlineCacheTests : IDisposable
{
    private const string TestVersion = "99.98.7";
    private const string LegacyTaggedVersion = "99.98.6";

    private readonly ComponentManagementService _service = new();

    public void Dispose()
    {
        foreach (var version in new[] { TestVersion, LegacyTaggedVersion, "v" + LegacyTaggedVersion })
        {
            try { _service.DeleteStreamlineCache(version); } catch { /* best-effort cleanup */ }
        }
    }

    /// <summary>Writes a cache directory holding the marker DLL the cache check looks for.</summary>
    private string SeedCachedVersion(string versionDirName, bool includeMarkerDll = true)
    {
        var dir = _service.GetStreamlineCachePath(versionDirName);
        Directory.CreateDirectory(dir);
        if (includeMarkerDll)
            File.WriteAllBytes(Path.Combine(dir, "sl.common.dll"), [1, 2, 3]);
        return dir;
    }

    [Fact]
    public void IsStreamlineCached_UnknownVersion_IsFalse()
    {
        _service.IsStreamlineCached(TestVersion).Should().BeFalse();
    }

    [Fact]
    public void IsStreamlineCached_WithMarkerDll_IsTrue()
    {
        SeedCachedVersion(TestVersion);

        _service.IsStreamlineCached(TestVersion).Should().BeTrue();
    }

    [Fact]
    public void IsStreamlineCached_DirectoryWithoutMarkerDll_IsFalse()
    {
        // A download interrupted after the directory was created but before the runtime DLLs
        // landed must not be mistaken for a usable cache.
        SeedCachedVersion(TestVersion, includeMarkerDll: false);
        File.WriteAllBytes(Path.Combine(_service.GetStreamlineCachePath(TestVersion), "sl.dlss.dll"), [1]);

        _service.IsStreamlineCached(TestVersion).Should().BeFalse(
            "sl.common.dll is the marker the install step also checks for");
    }

    [Fact]
    public void GetDownloadedStreamlineVersions_ListsACachedVersion()
    {
        SeedCachedVersion(TestVersion);

        _service.GetDownloadedStreamlineVersions().Should().Contain(TestVersion);
    }

    [Fact]
    public void GetDownloadedStreamlineVersions_IgnoresDirectoriesWithoutTheMarkerDll()
    {
        SeedCachedVersion(TestVersion, includeMarkerDll: false);

        _service.GetDownloadedStreamlineVersions().Should().NotContain(TestVersion);
    }

    [Fact]
    public void GetDownloadedStreamlineVersions_MigratesLegacyVPrefixedDirectory()
    {
        // Older builds cached under the raw tag ("v2.14.1"); the release list normalizes to the
        // bare number, so without this migration the same version shows up twice and never
        // matches a pinned selection.
        SeedCachedVersion("v" + LegacyTaggedVersion);

        var versions = _service.GetDownloadedStreamlineVersions();

        versions.Should().Contain(LegacyTaggedVersion);
        versions.Should().NotContain("v" + LegacyTaggedVersion);
        _service.IsStreamlineCached(LegacyTaggedVersion).Should().BeTrue(
            "the migrated directory must be reachable under its canonical name");
    }

    [Fact]
    public void GetDownloadedStreamlineVersions_OrdersNewestFirst()
    {
        SeedCachedVersion(TestVersion);          // 99.98.7
        SeedCachedVersion(LegacyTaggedVersion);  // 99.98.6

        var versions = _service.GetDownloadedStreamlineVersions();

        versions.IndexOf(TestVersion).Should().BeLessThan(versions.IndexOf(LegacyTaggedVersion),
            "the local-cache fallback installs the first entry, so it must be the newest one");
    }

    [Fact]
    public void DeleteStreamlineCache_RemovesTheVersionDirectory()
    {
        var dir = SeedCachedVersion(TestVersion);
        Directory.Exists(dir).Should().BeTrue();

        _service.DeleteStreamlineCache(TestVersion);

        Directory.Exists(dir).Should().BeFalse();
        _service.IsStreamlineCached(TestVersion).Should().BeFalse();
    }
}
