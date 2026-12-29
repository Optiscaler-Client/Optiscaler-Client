// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Services;

/// <summary>
/// Infrastructure implementation: the only place these OS facts are read. All values are
/// derived from the same platform decisions the service factory and scanners already make.
/// </summary>
public sealed class PlatformCapabilities : IPlatformCapabilities
{
    public bool SupportsXbox => OperatingSystem.IsWindows();

    public bool SupportsLutris => OperatingSystem.IsLinux();

    public bool SupportsDlssNrOnAmd => OperatingSystem.IsWindows() || OperatingSystem.IsLinux();

    public bool SupportsAmdNrBridge => OperatingSystem.IsWindows();

    public bool SupportsDefenderExclusion => OperatingSystem.IsWindows();

    public bool SupportsDesktopIntegration => OperatingSystem.IsLinux();
}
