// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.IO;
using System.Threading.Tasks;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

public sealed class BackupStoreHashCacheTests : IDisposable
{
    private readonly TempDirectoryFixture _fixture = new("backup-hash-cache");

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public void HashCache_IsOwnedPerBackupStoreInstanceAndUsesInjectedRoot()
    {
        var storeRootA = _fixture.NewDir("store-root-a");
        var storeRootB = _fixture.NewDir("store-root-b");
        var gameDir = _fixture.NewDir("game");
        var cacheDir = _fixture.NewDir("cache");
        File.WriteAllText(Path.Combine(gameDir, "renamed.dll"), "SHARED-CONTENT");
        File.WriteAllText(Path.Combine(cacheDir, "cached.dll"), "SHARED-CONTENT");

        var first = new BackupStoreService(new AppDataRoot(storeRootA));
        var second = new BackupStoreService(new AppDataRoot(storeRootB));

        Assert.StartsWith(storeRootA, first.GetBackupRoot(gameDir));
        Assert.StartsWith(storeRootB, second.GetBackupRoot(gameDir));
        Assert.Equal(0, first.HashCacheEntryCount);
        Assert.Equal(0, second.HashCacheEntryCount);

        Assert.Contains("renamed.dll",
            first.FindResiduesInGameDir(gameDir, ["renamed.dll"], [cacheDir]));
        Assert.Equal(1, first.HashCacheEntryCount);
        Assert.Equal(0, second.HashCacheEntryCount);

        Assert.Contains("renamed.dll",
            second.FindResiduesInGameDir(gameDir, ["renamed.dll"], [cacheDir]));
        Assert.Equal(1, second.HashCacheEntryCount);
    }

    [Fact]
    public async Task FindResiduesInGameDir_ConcurrentCallsAreThreadSafe()
    {
        var storeRoot = _fixture.NewDir("store-root");
        var gameDir = _fixture.NewDir("game");
        var cacheDir = _fixture.NewDir("cache");
        File.WriteAllText(Path.Combine(gameDir, "renamed.dll"), "SHARED-CONTENT");
        File.WriteAllText(Path.Combine(cacheDir, "cached.dll"), "SHARED-CONTENT");
        var store = new BackupStoreService(new AppDataRoot(storeRoot));

        var tasks = new Task[16];
        for (var i = 0; i < tasks.Length; i++)
        {
            tasks[i] = Task.Run(() =>
            {
                var residues = store.FindResiduesInGameDir(gameDir, ["renamed.dll"], [cacheDir]);
                Assert.Contains("renamed.dll", residues);
            });
        }

        await Task.WhenAll(tasks);
        Assert.Equal(1, store.HashCacheEntryCount);
    }
}
