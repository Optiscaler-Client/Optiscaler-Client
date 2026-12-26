using Avalonia.Headless.XUnit;
using FluentAssertions;
using OptiscalerClient.Services;
using OptiscalerClient.Tests.Common;
using OptiscalerClient.Views;
using Xunit;

namespace OptiscalerClient.Tests.Shared.UI;

[Trait("OS", "Shared")]
/// <summary>
/// Tests for the GPU badge in MainWindow that must pass on both Windows and Linux.
///
/// What we verify:
///   - When a GPU is detected, TxtGpuInfo contains the real GPU name (not any fallback string).
///   - When no GPU is detected, TxtGpuInfo shows the fallback — NOT a real GPU name.
///
/// The fake <see cref="FakeGpuDetectionService"/> is used so these tests never rely on
/// real hardware or OS-specific WMI/sysfs calls.
/// </summary>
public class GpuBadgeSharedTests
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
    [AvaloniaFact]
    public async Task GpuBadge_WhenNoGpuDetected_DoesNotShowGpuName()
    {
        // Arrange – empty array = no GPU
        var fakeService = new FakeGpuDetectionService();

        const string unexpectedName = "NVIDIA GeForce RTX 4090";

        // Act
        var window = new MainWindow(fakeService);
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
}
