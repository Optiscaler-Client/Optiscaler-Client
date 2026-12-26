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

using System.Diagnostics;
using System.Runtime.Versioning;
using OptiscalerClient.Services;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests;

[SupportedOSPlatform("linux")]
public sealed class LinuxGpuDetectionServiceProcessTests
{
    [PlatformFact(TestPlatform.Linux)]
    public async Task RunProcessAsync_ReturnsFirstLineOrAllLines()
    {
        var firstLine = await LinuxGpuDetectionService.RunProcessAsync(
            "/bin/sh", "-c \"printf 'line-one\\nline-two\\n'\"", timeoutMs: 3000);
        var allLines = await LinuxGpuDetectionService.RunProcessAsync(
            "/bin/sh", "-c \"printf 'line-one\\nline-two\\n'\"", timeoutMs: 3000, readAllLines: true);

        Assert.Equal("line-one", firstLine);
        Assert.Equal("line-one\nline-two\n", allLines);
    }

    [PlatformFact(TestPlatform.Linux)]
    public async Task RunProcessAsync_ReturnsNullWhenProcessTimesOut()
    {
        var stopwatch = Stopwatch.StartNew();

        var result = await LinuxGpuDetectionService.RunProcessAsync(
            "/bin/sleep", "10", timeoutMs: 150);

        stopwatch.Stop();
        Assert.Null(result);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(4),
            $"Timed-out process took too long to return: {stopwatch.Elapsed}");
    }

    [PlatformFact(TestPlatform.Linux)]
    public async Task RunProcessAsync_ReturnsNullForMissingExecutable()
    {
        var result = await LinuxGpuDetectionService.RunProcessAsync(
            "/nonexistent/optiscaler-test-binary", string.Empty, timeoutMs: 1000);

        Assert.Null(result);
    }
}
