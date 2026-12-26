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
using System.Threading;
using System.Threading.Tasks;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

public sealed class RuntimeStateTests
{
    [Fact]
    public void SeparateRuntimeStates_DoNotShareInjectedRootOrCaches()
    {
        using var fixture = new TempDirectoryFixture("runtime-state");
        var firstRoot = fixture.NewDir("first");
        var secondRoot = fixture.NewDir("second");
        var first = new AppRuntimeState(firstRoot);
        var second = new AppRuntimeState(secondRoot);

        Assert.Equal(firstRoot, first.AppDataRoot.RootPath);
        Assert.Equal(secondRoot, second.AppDataRoot.RootPath);

        var firstCache = first.Caches.GetOrCreate("shared-key", () => new TestState("first"));
        var secondCache = second.Caches.GetOrCreate("shared-key", () => new TestState("second"));

        Assert.NotSame(firstCache, secondCache);
        Assert.Equal("first", firstCache.Value);
        Assert.Equal("second", secondCache.Value);
        Assert.Same(firstCache, first.Caches.GetOrCreate("shared-key", () => new TestState("unexpected")));
    }

    [Fact]
    public void CacheRegistry_RemoveAndClear_AffectOnlyTheirOwnRegistry()
    {
        var first = new CacheRegistry();
        var second = new CacheRegistry();
        var value = first.GetOrCreate("key", () => new TestState("one"));
        second.GetOrCreate("key", () => new TestState("two"));

        Assert.True(first.TryGet<TestState>("key", out var found));
        Assert.Same(value, found);

        Assert.True(first.Remove("key"));
        Assert.False(first.TryGet<TestState>("key", out _));
        Assert.True(second.TryGet<TestState>("key", out _));

        second.Clear();
        Assert.False(second.TryGet<TestState>("key", out _));
    }

    [Fact]
    public void CacheRegistry_TypeMismatchForSameKey_ThrowsInsteadOfOverwriting()
    {
        var registry = new CacheRegistry();
        registry.GetOrCreate("key", () => new TestState("value"));

        Assert.Throws<InvalidOperationException>(
            () => registry.GetOrCreate<string>("key", () => "other"));
    }

    [Fact]
    public async Task CacheRegistry_ConcurrentGetOrCreate_CreatesExactlyOneInstance()
    {
        var registry = new CacheRegistry();
        var creations = 0;
        var results = new TestState[64];

        await Parallel.ForEachAsync(
            System.Linq.Enumerable.Range(0, results.Length),
            async (index, cancellationToken) =>
            {
                await Task.Yield();
                results[index] = registry.GetOrCreate("concurrent", () =>
                {
                    Interlocked.Increment(ref creations);
                    Thread.Sleep(10);
                    return new TestState("singleton");
                });
                cancellationToken.ThrowIfCancellationRequested();
            });

        Assert.Equal(1, creations);
        Assert.All(results, result => Assert.Same(results[0], result));
    }

    [Fact]
    public void FixedClock_ReportsStableUtcAndLocalTime()
    {
        var instant = new DateTime(2026, 9, 10, 12, 30, 0, DateTimeKind.Utc);
        var clock = new FixedClock(instant);

        Assert.Equal(instant, clock.UtcNow);
        Assert.Equal(instant.ToLocalTime(), clock.Now);
        Assert.Equal(instant, new AppRuntimeState(new AppDataRoot("ignored-root"), clock).Clock.UtcNow);
    }

    private sealed class TestState
    {
        public TestState(string value) => Value = value;

        public string Value { get; }
    }
}
