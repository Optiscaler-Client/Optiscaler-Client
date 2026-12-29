// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Services;

namespace OptiscalerClient.Views;

/// <summary>
/// View-layer translation of <see cref="IPlatformCapabilities"/> into the platform decisions the
/// UI makes. Windows-only flags (Xbox launcher, Defender exclusion, AMD-NR-bridge) and Linux-only
/// flags (Lutris, desktop integration) all describe the same OS fact in the infrastructure
/// implementation, so any of them is a valid signal for a platform branch. The View code only
/// ever reads these extensions; it never queries <c>OperatingSystem</c> itself.
/// </summary>
public static class PlatformViewCapabilities
{
    public static bool IsWindows(this IPlatformCapabilities capabilities) =>
        capabilities.SupportsXbox || capabilities.SupportsDefenderExclusion || capabilities.SupportsAmdNrBridge;

    public static bool IsLinux(this IPlatformCapabilities capabilities) =>
        capabilities.SupportsLutris || capabilities.SupportsDesktopIntegration;

    /// <summary>Mode to use when the daniel mod is selected with no explicit mode.</summary>
    public static string DlssNrMode(this IPlatformCapabilities capabilities) =>
        capabilities.IsWindows() ? "daniel-only" : AmdNrBridgeService.BridgeMode;

    /// <summary>Mode offered by the Settings/Quick Install selectors.</summary>
    public static string DefaultDlssNrMode(this IPlatformCapabilities capabilities) =>
        capabilities.IsWindows() ? "daniel-only" : "daniel-and-opti";
}
