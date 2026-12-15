using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using Xunit;

namespace OptiscalerClient.Tests;

public class InstallationManifestHelperTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TrackManifestFileMutation_BlankPathAddsNoRecords(string? relativePath)
    {
        var manifest = new InstallationManifest();

        InstallationManifestHelper.TrackManifestFileMutation(manifest, relativePath!, true, "pre", "post");
        InstallationManifestHelper.TrackManifestFileMutation(manifest, relativePath!, false, "pre", "post");

        Assert.Empty(manifest.FilesOverwritten);
        Assert.Empty(manifest.FilesCreated);
    }

    [Fact]
    public void TrackManifestFileMutation_NewOverwrittenRecordKeepsBackupPathAndHashes()
    {
        var manifest = new InstallationManifest();

        InstallationManifestHelper.TrackManifestFileMutation(
            manifest, "dxgi.dll", existedBefore: true, preInstallHash: "PRE", postInstallHash: "POST");

        var record = Assert.Single(manifest.FilesOverwritten);
        Assert.Equal("dxgi.dll", record.RelativePath);
        Assert.Equal("dxgi.dll", record.BackupRelativePath);
        Assert.True(record.ExistedBefore);
        Assert.Equal("PRE", record.PreInstallSha256);
        Assert.Equal("POST", record.PostInstallSha256);
        Assert.Empty(manifest.FilesCreated);
    }

    [Fact]
    public void TrackManifestFileMutation_NewCreatedRecordHasNoBackupAndNoPreHash()
    {
        var manifest = new InstallationManifest();

        InstallationManifestHelper.TrackManifestFileMutation(
            manifest, "OptiScaler.dll", existedBefore: false, preInstallHash: "IGNORED", postInstallHash: "POST");

        var record = Assert.Single(manifest.FilesCreated);
        Assert.Equal("OptiScaler.dll", record.RelativePath);
        Assert.Null(record.BackupRelativePath);
        Assert.False(record.ExistedBefore);
        Assert.Null(record.PreInstallSha256);
        Assert.Equal("POST", record.PostInstallSha256);
        Assert.Empty(manifest.FilesOverwritten);
    }

    [Fact]
    public void TrackManifestFileMutation_SamePathDifferentCaseUpdatesRecordWithoutDuplicate()
    {
        var manifest = new InstallationManifest();

        InstallationManifestHelper.TrackManifestFileMutation(manifest, "dxgi.dll", true, "PRE-1", "POST-1");
        InstallationManifestHelper.TrackManifestFileMutation(manifest, "DXGI.DLL", true, "PRE-2", "POST-2");

        var record = Assert.Single(manifest.FilesOverwritten);
        Assert.Equal("dxgi.dll", record.RelativePath);
        Assert.Equal("PRE-2", record.PreInstallSha256);
        Assert.Equal("POST-2", record.PostInstallSha256);
    }

    [Fact]
    public void TrackManifestFileMutation_RepeatedCreatedMutationRefreshesPostHash()
    {
        var manifest = new InstallationManifest();

        InstallationManifestHelper.TrackManifestFileMutation(manifest, "nvngx.dll", false, null, "HASH-1");
        InstallationManifestHelper.TrackManifestFileMutation(manifest, "NVNGX.DLL", false, "IGNORED", "HASH-2");

        var record = Assert.Single(manifest.FilesCreated);
        Assert.Null(record.PreInstallSha256);
        Assert.Equal("HASH-2", record.PostInstallSha256);
    }

    [Theory]
    [InlineData("DXGI.DLL", true)]
    [InlineData("dxgi.dll", true)]
    [InlineData("nvngx.dll", false)]
    [InlineData("missing.dll", false)]
    public void WasAbsentBeforeInstall_UsesPreInstallSnapshotIgnoringCase(string relativePath, bool expected)
    {
        var manifest = new InstallationManifest();
        manifest.PreInstallKeyFiles.Add(new KeyFileSnapshot { RelativePath = "dxgi.dll", Existed = false });
        manifest.PreInstallKeyFiles.Add(new KeyFileSnapshot { RelativePath = "nvngx.dll", Existed = true });

        Assert.Equal(expected, InstallationManifestHelper.WasAbsentBeforeInstall(manifest, relativePath));
    }

    [Theory]
    [InlineData("amd_fidelityfx_dx12.dll", true)]
    [InlineData("OptiScaler/amd_fidelityfx_loader_dx12.dll", true)]
    [InlineData("AMD_FIDELITYFX_DX12.DLL", true)]
    [InlineData("nvngx_dlss.dll", false)]
    [InlineData("amdxcffx64.dll", false)]
    [InlineData("amd_fidelityfx.dll", false)]
    [InlineData("prefix_amd_fidelityfx_dx12.dll", false)]
    public void IsGameOwnableFfxDll_MatchesOnlyTheSdkPrefix(string relativePath, bool expected)
        => Assert.Equal(expected, InstallationManifestHelper.IsGameOwnableFfxDll(relativePath));

    [Fact]
    public void BuildPreInstallStateMap_NullManifestOrNullListReturnsEmptyMap()
    {
        Assert.Empty(InstallationManifestHelper.BuildPreInstallStateMap(null));

        var manifest = new InstallationManifest { PreInstallKeyFiles = null! };
        Assert.Empty(InstallationManifestHelper.BuildPreInstallStateMap(manifest));
    }

    [Fact]
    public void BuildPreInstallStateMap_SkipsBlankPathsAndLetsLastSnapshotWin()
    {
        var manifest = new InstallationManifest();
        manifest.PreInstallKeyFiles.Add(new KeyFileSnapshot { RelativePath = "   ", Existed = false });
        manifest.PreInstallKeyFiles.Add(new KeyFileSnapshot { RelativePath = "dxgi.dll", Existed = true });
        var latest = new KeyFileSnapshot { RelativePath = "DXGI.DLL", Existed = false, Sha256 = "NEW" };
        manifest.PreInstallKeyFiles.Add(latest);

        var map = InstallationManifestHelper.BuildPreInstallStateMap(manifest);

        Assert.Single(map);
        Assert.Same(latest, map["DxGi.Dll"]);
    }

    [Fact]
    public void FindCacheFile_MatchesFileNameIgnoringCaseAndReturnsFirstHit()
    {
        var cacheFiles = new[]
        {
            "Cache/OptiScaler/OptiScaler.DLL",
            "Cache/nvngx/nvngx.dll"
        };

        Assert.Equal("Cache/OptiScaler/OptiScaler.DLL",
            InstallationManifestHelper.FindCacheFile(cacheFiles, "optiscaler.dll"));
    }

    [Fact]
    public void FindCacheFile_NoMatchReturnsNull()
        => Assert.Null(InstallationManifestHelper.FindCacheFile(
            new[] { "Cache/OptiScaler/OptiScaler.dll" }, "dxgi.dll"));

    [Fact]
    public void ShouldRemovePluginsDirectory_EmptyOrOnlyOurAsiFilesIsSafe()
    {
        string[] ours = ["OptiPatcher.asi", "XeFGUnlock.asi", "amd_nr_bridge.asi"];

        Assert.True(InstallationManifestHelper.ShouldRemovePluginsDirectory([], ours));
        Assert.True(InstallationManifestHelper.ShouldRemovePluginsDirectory(
            ["plugins/OPTIPATCHER.asi", "plugins/xefgunlock.asi"], ours));
    }

    [Fact]
    public void ShouldRemovePluginsDirectory_ForeignFilesAndSubdirectoriesKeepTheFolder()
    {
        string[] ours = ["OptiPatcher.asi"];

        Assert.False(InstallationManifestHelper.ShouldRemovePluginsDirectory(
            ["plugins/OptiPatcher.asi", "plugins/cyber_engine_tweaks.asi"], ours));
        Assert.False(InstallationManifestHelper.ShouldRemovePluginsDirectory(
            ["plugins/OptiPatcher.asi", "plugins/another_mod"], ours));
        Assert.False(InstallationManifestHelper.ShouldRemovePluginsDirectory(
            ["plugins/unknown.asi"], ours));
    }

    [Fact]
    public void ShouldRemovePluginsDirectory_NoKnownNamesMeansOnlyEmptyFolderIsRemoved()
        => Assert.False(InstallationManifestHelper.ShouldRemovePluginsDirectory(["plugins/OptiPatcher.asi"]));

    [Fact]
    public void GetSafeRelativePaths_DropsManifestEntriesThatEscapeTheGameDirectory()
    {
        var manifestPaths = new[]
        {
            "OptiScaler.dll",
            "plugins/OptiPatcher.asi",
            ".." + Path.DirectorySeparatorChar + "other-game" + Path.DirectorySeparatorChar + "save.dll",
            "sub/../../evil.dll",
            "..\\evil.dll",
            Path.Combine(Path.GetPathRoot(Path.GetTempPath())!, "etc", "passwd"),
            ""
        };

        Assert.Equal(
            new[] { "OptiScaler.dll", "plugins/OptiPatcher.asi" },
            InstallationManifestHelper.GetSafeRelativePaths(manifestPaths));
    }

    [Fact]
    public void IsSafeRelativePath_RejectsRootAndBlankPaths()
    {
        Assert.False(InstallationManifestHelper.IsSafeRelativePath("   "));
        Assert.False(InstallationManifestHelper.IsSafeRelativePath(Path.GetPathRoot(Path.GetTempPath())!));
        Assert.True(InstallationManifestHelper.IsSafeRelativePath("OptiScaler/streamline/sl.common.dll"));
    }
}
