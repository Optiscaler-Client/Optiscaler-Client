// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Services;

/// <summary>
/// Capability flags callers can use instead of scattering <c>OperatingSystem.Is*</c> checks
/// through UI and business logic. Obtained from <see cref="PlatformServiceFactory"/>.
/// </summary>
public interface IPlatformCapabilities
{
    /// <summary>Native Xbox launcher scanner/integration is available.</summary>
    bool SupportsXbox { get; }

    /// <summary>Lutris launcher scanner is available.</summary>
    bool SupportsLutris { get; }

    /// <summary>DLSS neural rendering on AMD (daniel-only on Windows, wrapper on Linux).</summary>
    bool SupportsDlssNrOnAmd { get; }

    /// <summary>AMD-NR-bridge mode is offered.</summary>
    bool SupportsAmdNrBridge { get; }

    /// <summary>Windows Defender path exclusions can be requested.</summary>
    bool SupportsDefenderExclusion { get; }

    /// <summary>Per-user desktop entry registration is applicable.</summary>
    bool SupportsDesktopIntegration { get; }
}
