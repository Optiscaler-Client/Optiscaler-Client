using Avalonia.Controls;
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
    // ── Known fallback strings that must NOT appear when a GPU is detected ─────────────
    private static readonly string[] KnownFallbacks =
    [
        "Detecting GPU",   // TxtDefaultGpu (loading state)
        "No GPU detected", // TxtNoGpu
        "GPU detection failed", // TxtGpuFail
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

        // Wait for LoadGpuInfoAsync + Dispatcher.UIThread.Post to complete
        var badge = await WaitForGpuBadgeAsync(window);

        // Assert
        badge.Should().NotBeNull("the TxtGpuInfo control must exist in MainWindow");
        badge!.Text.Should().Contain(gpuName,
            because: "when a GPU is detected, its name must appear in the badge");
        badge.Text.Should().NotContainAny(KnownFallbacks,
            because: "fallback strings must not be shown when a GPU was successfully detected");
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

        var badge = await WaitForGpuBadgeAsync(window);

        // Assert
        badge.Should().NotBeNull();
        badge!.Text.Should().NotContain(unexpectedName,
            because: "without a GPU the badge must not show a GPU model name");
    }
}
