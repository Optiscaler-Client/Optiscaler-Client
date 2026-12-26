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
