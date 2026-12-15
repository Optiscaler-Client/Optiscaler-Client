using OptiscalerClient.Helpers;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>
/// Failure-path coverage for undo operations. The backup store is the only copy of a game's
/// original files, so a failed restore must never be treated as a successful cleanup.
/// </summary>
public sealed class RestoreRollbackSafetyTests : IDisposable
{
    private readonly TempDirectoryFixture _fixture = new("rollback-safety");

    private string NewGameDir(string label) => _fixture.NewDir(label);

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void FailedRestore_KeepsBackupOnDiskUntilEveryOriginalIsRestored()
    {
        var gameDir = NewGameDir("failed-restore-keeps-backup");
        var gameFile = Path.Combine(gameDir, "dxgi.dll");
        File.WriteAllText(gameFile, "ORIGINAL");

        var store = new BackupStoreService();
        Assert.True(store.BackupFile(gameDir, gameDir, "dxgi.dll"));
        var backupFile = Path.Combine(store.GetFilesDir(gameDir), "dxgi.dll");
        Assert.True(File.Exists(backupFile));

        File.WriteAllText(gameFile, "MODDED");

        // A locked/corrupt original makes the restore fail. Cleanup must not delete the backup.
        var failures = RestoreSafety.RestoreAll(["dxgi.dll"], _ => false);
        if (RestoreSafety.CanDeleteBackup(failures))
            store.DeleteBackup(gameDir);

        Assert.Equal(["dxgi.dll"], failures);
        Assert.True(File.Exists(backupFile), "the backup is the only remaining copy and must survive");
        Assert.Equal("MODDED", File.ReadAllText(gameFile));

        // Once the restore succeeds, cleanup is allowed to drop the backup.
        var retry = RestoreSafety.RestoreAll(["dxgi.dll"], path => store.RestoreFile(gameDir, gameDir, path));
        Assert.Empty(retry);
        if (RestoreSafety.CanDeleteBackup(retry))
            store.DeleteBackup(gameDir);

        Assert.Equal("ORIGINAL", File.ReadAllText(gameFile));
        Assert.False(Directory.Exists(store.GetFilesDir(gameDir)));
    }

    [Fact]
    public void RollbackAll_RecordsEveryFailedPathAndContinuesTheRest()
    {
        var result = new RollbackResult();
        var attempted = new List<string>();
        var logged = new List<string>();

        RestoreSafety.RollbackAll(
            [
                new RollbackAction("dxgi.dll", () => attempted.Add("dxgi.dll")),
                new RollbackAction("version.dll", () =>
                {
                    attempted.Add("version.dll");
                    throw new IOException("file is locked by the game");
                }),
                new RollbackAction("winmm.dll", () => attempted.Add("winmm.dll")),
            ],
            result,
            (path, _) => logged.Add(path));

        Assert.Equal(["dxgi.dll", "version.dll", "winmm.dll"], attempted);
        Assert.Equal(["version.dll"], result.FailedPaths);
        Assert.Equal(["version.dll"], logged);
        Assert.Equal(2, result.Processed);
        Assert.True(result.HasFailures);
    }

    [Fact]
    public void RethrowPreservingType_DoesNotWrapTheOriginalException()
    {
        var original = new IOException("disk full while restoring dxgi.dll");

        Exception? caught = null;
        try
        {
            throw RestoreSafety.RethrowPreservingType(original);
        }
        catch (Exception ex)
        {
            caught = ex;
        }

        Assert.Same(original, caught);
        Assert.IsType<IOException>(caught);
        Assert.Equal("disk full while restoring dxgi.dll", caught!.Message);
    }
}
