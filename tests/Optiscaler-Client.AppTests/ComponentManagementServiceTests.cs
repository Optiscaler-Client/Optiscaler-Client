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

using System.IO.Compression;
using OptiscalerClient.Services;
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
        var service = new ComponentManagementService();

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
        var service = new ComponentManagementService();
        var escaped = Path.Combine(AppPaths.GetAppDataRoot(), "Cache", "escaped-apptests.dll");

        await Assert.ThrowsAnyAsync<InvalidOperationException>(
            () => service.ImportCustomOptiScalerVersionAsync(zip));

        Assert.False(File.Exists(escaped));
        Assert.False(Directory.Exists(service.GetOptiScalerCachePath("custom-evil-package")));
        Assert.DoesNotContain("custom-evil-package", service.Config.CustomOptiScalerVersions);
    }
}
