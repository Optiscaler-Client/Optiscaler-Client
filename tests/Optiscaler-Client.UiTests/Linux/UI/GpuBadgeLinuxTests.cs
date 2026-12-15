using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using OptiscalerClient.Services;
using OptiscalerClient.Tests.Common;
using OptiscalerClient.Views;
using Xunit;

namespace OptiscalerClient.Tests.Linux.UI;

[Trait("OS", "Linux")]
/// <summary>
/// Tests for the GPU badge that are specific to Linux.
/// Each test guards itself with an OS check and returns immediately on Windows/macOS,
/// because <c>AvaloniaFactAttribute</c> is sealed and cannot be subclassed.
///
/// Linux-specific scenarios tested here:
///   - The badge shows the 🔴 icon for AMD (common on Linux gaming rigs).
///   - The badge shows the 🔵 icon for Intel iGPUs (common on Linux laptops).
/// </summary>
public class GpuBadgeLinuxTests
{
    /// <summary>
    /// LINUX-ONLY TEST.
    ///
    /// Given: Linux context + fake AMD GPU (common on Linux gaming rigs).
    /// When:  MainWindow loads.
    /// Then:  Badge shows the 🔴 icon and the GPU name.
    /// </summary>
    [AvaloniaFact]
    public async Task GpuBadge_OnLinux_WithAmdGpu_ShowsRedIconAndName()
    {
        if (!OperatingSystem.IsLinux()) return; // skip on Windows/macOS

        // Arrange
        const string gpuName = "AMD Radeon RX 6700 XT";
        var fakeService = new FakeGpuDetectionService(new GpuInfo
        {
            Name = gpuName,
            Vendor = GpuVendor.AMD,
            VideoMemoryBytes = 12ul * 1024 * 1024 * 1024
        });

        // Act
        var window = new MainWindow(fakeService);
        window.Show();
        var badge = await WaitForGpuBadgeAsync(window);

        // Assert
        badge.Should().NotBeNull();
        badge!.Text.Should().StartWith("🔴",
            because: "AMD GPUs use the red circle icon on the badge on Linux too");
        badge.Text.Should().Contain(gpuName);
    }

    private static async Task<TextBlock?> WaitForGpuBadgeAsync(MainWindow window)
    {
        var deadline = Environment.TickCount64 + 3000;
        TextBlock? badge = null;
        while (Environment.TickCount64 < deadline)
        {
            badge = window.FindControl<TextBlock>("TxtGpuInfo");
            if (badge?.Text is { Length: > 0 } text && !text.Contains("Detecting", StringComparison.OrdinalIgnoreCase))
                return badge;
            await Task.Delay(50);
        }
        return badge;
    }

    /// <summary>
    /// LINUX-ONLY TEST.
    ///
    /// Given: Linux context + fake Intel iGPU (typical on laptops).
    /// When:  MainWindow loads.
    /// Then:  Badge shows the 🔵 icon and the GPU name.
    /// </summary>
    [AvaloniaFact]
    public async Task GpuBadge_OnLinux_WithIntelGpu_ShowsBlueIconAndName()
    {
        if (!OperatingSystem.IsLinux()) return; // skip on Windows/macOS

        // Arrange
        const string gpuName = "Intel Arc A770";
        var fakeService = new FakeGpuDetectionService(new GpuInfo
        {
            Name = gpuName,
            Vendor = GpuVendor.Intel,
            VideoMemoryBytes = 16ul * 1024 * 1024 * 1024
        });

        // Act
        var window = new MainWindow(fakeService);
        window.Show();
        var badge = await WaitForGpuBadgeAsync(window);

        // Assert
        badge.Should().NotBeNull();
        badge!.Text.Should().StartWith("🔵",
            because: "Intel GPUs use the blue circle icon on the badge");
        badge.Text.Should().Contain(gpuName);
    }
}
