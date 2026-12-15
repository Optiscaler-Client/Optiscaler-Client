using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public sealed class RestoreSafetyTests
{
    [Fact]
    public void RestoreAll_RecordsFailedPathButContinuesWithTheRest()
    {
        var attempted = new List<string>();
        var failures = RestoreSafety.RestoreAll(
            ["dxgi.dll", "version.dll", "nvngx.dll"],
            path =>
            {
                attempted.Add(path);
                return path != "version.dll";
            });

        Assert.Equal(["dxgi.dll", "version.dll", "nvngx.dll"], attempted);
        Assert.Equal(["version.dll"], failures);
    }

    [Fact]
    public void RestoreAll_ConvertsThrowingRestoreIntoARecordedFailure()
    {
        var failures = RestoreSafety.RestoreAll(
            ["dxgi.dll", "locked.dll", "winmm.dll"],
            path => path == "locked.dll"
                ? throw new IOException("file in use")
                : true);

        Assert.Equal(["locked.dll"], failures);
    }

    [Fact]
    public void RestoreAll_SkipsBlankManifestEntries()
    {
        var failures = RestoreSafety.RestoreAll(
            ["", "   ", null!, "dxgi.dll"],
            _ => false);

        Assert.Equal(["dxgi.dll"], failures);
    }

    [Fact]
    public void CanDeleteBackup_OnlyWhenNothingFailed()
    {
        Assert.True(RestoreSafety.CanDeleteBackup([]));
        Assert.False(RestoreSafety.CanDeleteBackup(["dxgi.dll"]));
    }
}
