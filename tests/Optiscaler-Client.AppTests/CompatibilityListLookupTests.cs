// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Reflection;
using System.Text.Json;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests;

public sealed class CompatibilityListLookupTests
{
    private const string LocalName = "Resident Evil 9 Requiem";
    private const string WikiName = "Resident Evil Requiem";

    /// <summary>Fuzzy results are remembered, so a refreshed list must not keep serving the old ones.</summary>
    [Fact]
    public void RememberedLookups_AreDiscardedWhenTheListChanges()
    {
        using var fixture = new TempDirectoryFixture("compat-lookup");
        WriteList(fixture.Root, "Unrelated Game", CompatibilityStatus.Compatible);
        var service = new CompatibilityListService(runtimeState: new AppRuntimeState(fixture.Root));

        AssertStatus(service, null);
        AssertStatus(service, null);

        Reload(service, fixture.Root, CompatibilityStatus.Compatible);
        AssertStatus(service, CompatibilityStatus.Compatible);
        AssertStatus(service, CompatibilityStatus.Compatible);

        Reload(service, fixture.Root, CompatibilityStatus.NotCompatible);
        AssertStatus(service, CompatibilityStatus.NotCompatible);
    }

    private static void AssertStatus(CompatibilityListService service, CompatibilityStatus? expected)
    {
        Assert.Equal(expected.HasValue, service.TryGetForGame(LocalName, out var entry));
        Assert.Equal(expected, entry?.Status);
    }

    private static void Reload(CompatibilityListService service, string root, CompatibilityStatus status)
    {
        WriteList(root, WikiName, status);
        typeof(CompatibilityListService)
            .GetMethod("LoadCache", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(service, null);
    }

    private static void WriteList(string root, string name, CompatibilityStatus status) =>
        File.WriteAllText(Path.Combine(root, "compatibility_list_cache.json"),
            JsonSerializer.Serialize(new CompatibilityListCache { Entries = [new() { GameName = name, Status = status }] }));
}
