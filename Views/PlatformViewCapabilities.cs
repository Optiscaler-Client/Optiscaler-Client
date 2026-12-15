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
