// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.IO.Compression;
using OptiscalerClient.Services;
using OptiscalerClient.Services.Components;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests;

/// <summary>Exercises the real ComponentManagementService (not the linked-source test stub) through
/// its public custom-import API. The zip-slip guard is verified end to end, including cleanup of
/// partially extracted archives.</summary>
public sealed class ComponentManagementServiceTests
{
    private static string WriteZip(string directory, string fileName, params string[] entries)
    {
        var path = Path.Combine(directory, fileName + ".zip");
        using (var stream = File.Create(path))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in entries)
            {
                var file = archive.CreateEntry(entry);
                using var writer = new StreamWriter(file.Open());
                writer.Write("payload");
            }
        }
        return path;
    }

    [Fact]
    public async Task ImportCustomOptiScalerVersion_StripsCommonPrefixAndRegistersVersion()
    {
        using var fixture = new TempDirectoryFixture("component-import");
        var zip = WriteZip(fixture.Root, "safe-package", "OptiScaler/nvngx.dll", "OptiScaler/OptiScaler.ini");
        var service = new ComponentManagementService(new ComponentServiceDependencies { AppDataRoot = fixture.Root });

        var version = await service.ImportCustomOptiScalerVersionAsync(zip);

        Assert.Equal("custom-safe-package", version);
        var cache = service.GetOptiScalerCachePath(version);
        Assert.Equal("payload", File.ReadAllText(Path.Combine(cache, "nvngx.dll")));
        Assert.Equal("payload", File.ReadAllText(Path.Combine(cache, "OptiScaler.ini")));
        Assert.False(File.Exists(Path.Combine(cache, "OptiScaler", "nvngx.dll")));
        Assert.Contains(version, service.Config.CustomOptiScalerVersions);
    }

    [Fact]
    public async Task ImportCustomOptiScalerVersion_RejectsZipSlipAndRemovesPartialExtraction()
    {
        using var fixture = new TempDirectoryFixture("component-zipslip");
        var zip = WriteZip(fixture.Root, "evil-package",
            "OptiScaler/nvngx.dll", "OptiScaler/../../escaped-apptests.dll");
        var service = new ComponentManagementService(new ComponentServiceDependencies { AppDataRoot = fixture.Root });
        var escaped = Path.Combine(fixture.Root, "Cache", "escaped-apptests.dll");

        await Assert.ThrowsAnyAsync<InvalidOperationException>(
            () => service.ImportCustomOptiScalerVersionAsync(zip));

        Assert.False(File.Exists(escaped));
        Assert.False(Directory.Exists(service.GetOptiScalerCachePath("custom-evil-package")));
        Assert.DoesNotContain("custom-evil-package", service.Config.CustomOptiScalerVersions);
    }
}
