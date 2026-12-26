using Avalonia.Headless.XUnit;
using FluentAssertions;
using OptiscalerClient.Services;
using OptiscalerClient.Tests.Common;
using OptiscalerClient.Views;
using Xunit;

namespace OptiscalerClient.Tests.Shared.UI;

/// <summary>
/// Tests for the GPU badge in MainWindow. Shared cases run on both Windows and Linux; the
/// platform-specific cases carry their own OS trait so CI selects them only on the matching OS.
/// The fake <see cref="FakeGpuDetectionService"/> is used so these tests never rely on real
/// hardware or OS-specific WMI/sysfs calls.
/// </summary>
public class GpuBadgeTests
{
    // Resolved from the current language at assertion time so these tests stay meaningful when
    // the machine has a saved non-English UI language.
    private static string[] KnownFallbackTexts() =>
    [
        GpuBadgeTestHelper.ResourceText("TxtDefaultGpu", "Detecting GPU…"),
        GpuBadgeTestHelper.ResourceText("TxtNoGpu", "⚠️ No GPU detected"),
        GpuBadgeTestHelper.ResourceText("TxtGpuFail", "⚠️ GPU detection failed"),
    ];

    /// <summary>
    /// SHARED TEST — runs on Windows and Linux.
    ///
    /// Given: a fake GPU service that returns a named GPU.
    /// When:  MainWindow loads.
    /// Then:  TxtGpuInfo contains the GPU name and does NOT contain any fallback string.
    /// </summary>
    [Trait("OS", "Shared")]
    [AvaloniaFact]
    public async Task GpuBadge_WhenGpuDetected_ShowsGpuNameNotFallback()
    {
        // Arrange
        const string gpuName = "NVIDIA GeForce RTX 4090";
        var fakeService = new FakeGpuDetectionService(new GpuInfo
        {
            Name = gpuName,
            Vendor = GpuVendor.NVIDIA,
            VideoMemoryBytes = 24ul * 1024 * 1024 * 1024,
            DriverVersion = "560.00"
        });

        // Act
        var window = new MainWindow(fakeService);
        window.Show();
        try
        {
            // Wait for LoadGpuInfoAsync + Dispatcher.UIThread.Post to complete
            var badge = await GpuBadgeTestHelper.WaitForGpuNameAsync(window, gpuName);

            // Assert
            badge.Should().NotBeNull("the TxtGpuInfo control must exist in MainWindow");
            badge!.Text.Should().Contain(gpuName,
                because: "when a GPU is detected, its name must appear in the badge");
            badge.Text.Should().NotContainAny(KnownFallbackTexts(),
                because: "fallback strings must not be shown when a GPU was successfully detected");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// SHARED TEST — runs on Windows and Linux.
    ///
    /// Given: a fake GPU service that returns NO GPUs.
    /// When:  MainWindow loads.
    /// Then:  TxtGpuInfo does NOT contain any real GPU name (it shows a fallback).
    /// </summary>
    [Trait("OS", "Shared")]
    [AvaloniaFact]
    public async Task GpuBadge_WhenNoGpuDetected_DoesNotShowGpuName()
    {
        // Arrange – empty array = no GPU
        var fakeService = new FakeGpuDetectionService();

        const string unexpectedName = "NVIDIA GeForce RTX 4090";

        // Act
        var window = new MainWindow(fakeService);
        try
        {
            window.Show();

            var badge = await GpuBadgeTestHelper.WaitForGpuBadgeAsync(window, text =>
                text.Equals(GpuBadgeTestHelper.ResourceText("TxtNoGpu", "⚠️ No GPU detected"), StringComparison.Ordinal) ||
                text.Equals(GpuBadgeTestHelper.ResourceText("TxtGpuFail", "⚠️ GPU detection failed"), StringComparison.Ordinal));

            // Assert
            badge.Should().NotBeNull();
            badge.Text.Should().BeOneOf(new[]
                {
                    GpuBadgeTestHelper.ResourceText("TxtNoGpu", "⚠️ No GPU detected"),
                    GpuBadgeTestHelper.ResourceText("TxtGpuFail", "⚠️ GPU detection failed"),
                },
                because: "without a GPU the badge must show a real fallback state");
            badge.Text.Should().NotContain(unexpectedName,
                because: "without a GPU the badge must not show a GPU model name");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// LINUX-ONLY TEST.
    ///
    /// Given: Linux context + fake AMD GPU (common on Linux gaming rigs).
    /// When:  MainWindow loads.
    /// Then:  Badge shows the 🔴 icon and the GPU name.
    /// </summary>
    [Trait("OS", "Linux")]
    [AvaloniaFact]
    public async Task GpuBadge_OnLinux_WithAmdGpu_ShowsRedIconAndName()
    {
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
        try
        {
            var badge = await GpuBadgeTestHelper.WaitForGpuNameAsync(window, gpuName);

            // Assert
            badge.Should().NotBeNull();
            badge!.Text.Should().StartWith("🔴",
                because: "AMD GPUs use the red circle icon on the badge on Linux too");
            badge.Text.Should().Contain(gpuName);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>
    /// LINUX-ONLY TEST.
    ///
    /// Given: Linux context + fake Intel iGPU (typical on laptops).
    /// When:  MainWindow loads.
    /// Then:  Badge shows the 🔵 icon and the GPU name.
    /// </summary>
    [Trait("OS", "Linux")]
    [AvaloniaFact]
    public async Task GpuBadge_OnLinux_WithIntelGpu_ShowsBlueIconAndName()
    {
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
        var badge = await GpuBadgeTestHelper.WaitForGpuNameAsync(window, gpuName);

        // Assert
        badge.Should().NotBeNull();
        badge!.Text.Should().StartWith("🔵",
            because: "Intel GPUs use the blue circle icon on the badge");
        badge.Text.Should().Contain(gpuName);
    }

    /// <summary>
    /// WINDOWS-ONLY TEST.
    ///
    /// Given: Windows context + fake NVIDIA GPU.
    /// When:  MainWindow loads.
    /// Then:  Badge text contains the 🟢 icon and the GPU name.
    /// </summary>
    [Trait("OS", "Windows")]
    [AvaloniaFact]
    public async Task GpuBadge_OnWindows_WithNvidiaGpu_ShowsGreenIconAndName()
    {
        // Arrange
        const string gpuName = "NVIDIA GeForce RTX 4080";
        var fakeService = new FakeGpuDetectionService(new GpuInfo
        {
            Name = gpuName,
            Vendor = GpuVendor.NVIDIA,
            VideoMemoryBytes = 16ul * 1024 * 1024 * 1024
        });

        // Act
        var window = new MainWindow(fakeService);
        window.Show();
        var badge = await GpuBadgeTestHelper.WaitForGpuNameAsync(window, gpuName);

        // Assert
        badge.Should().NotBeNull();
        badge!.Text.Should().StartWith("🟢",
            because: "NVIDIA GPUs use the green circle icon on the badge");
        badge.Text.Should().Contain(gpuName);
    }

    /// <summary>
    /// WINDOWS-ONLY TEST.
    ///
    /// Given: Windows context + fake AMD GPU.
    /// When:  MainWindow loads.
    /// Then:  Badge text contains the 🔴 icon and the GPU name.
    /// </summary>
    [Trait("OS", "Windows")]
    [AvaloniaFact]
    public async Task GpuBadge_OnWindows_WithAmdGpu_ShowsRedIconAndName()
    {
        // Arrange
        const string gpuName = "AMD Radeon RX 7900 XTX";
        var fakeService = new FakeGpuDetectionService(new GpuInfo
        {
            Name = gpuName,
            Vendor = GpuVendor.AMD,
            VideoMemoryBytes = 24ul * 1024 * 1024 * 1024
        });

        // Act
        var window = new MainWindow(fakeService);
        window.Show();
        var badge = await GpuBadgeTestHelper.WaitForGpuNameAsync(window, gpuName);

        // Assert
        badge.Should().NotBeNull();
        badge!.Text.Should().StartWith("🔴",
            because: "AMD GPUs use the red circle icon on the badge");
        badge.Text.Should().Contain(gpuName);
    }
}
