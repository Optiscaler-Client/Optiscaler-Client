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
