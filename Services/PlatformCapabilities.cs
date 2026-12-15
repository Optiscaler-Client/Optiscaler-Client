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
