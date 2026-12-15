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

using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>OS families a test is allowed to execute on.</summary>
[Flags]
public enum TestPlatform
{
    Linux = 1,
    MacOS = 2,
    Windows = 4,
    Unix = Linux | MacOS,
    All = Linux | MacOS | Windows
}

/// <summary>
/// Sets <see cref="FactAttribute.Skip"/> at discovery time, so an OS-dependent test shows up as
/// an explicit skip in the TRX instead of an early <c>return</c> that looks like a pass.
/// </summary>
public sealed class PlatformFactAttribute : FactAttribute
{
    public PlatformFactAttribute(TestPlatform platforms, string reason = "Platform-dependent behaviour.")
    {
        var current = Current;
        if ((platforms & current) == 0)
            Skip = $"Requires {platforms}, running on {current}. {reason}";
    }

    internal static TestPlatform Current =>
        OperatingSystem.IsWindows() ? TestPlatform.Windows :
        OperatingSystem.IsMacOS() ? TestPlatform.MacOS :
        OperatingSystem.IsLinux() ? TestPlatform.Linux : TestPlatform.All;
}

/// <summary>Same as <see cref="PlatformFactAttribute"/> for theories.</summary>
public sealed class PlatformTheoryAttribute : TheoryAttribute
{
    public PlatformTheoryAttribute(TestPlatform platforms, string reason = "Platform-dependent behaviour.")
    {
        var current = PlatformFactAttribute.Current;
        if ((platforms & current) == 0)
            Skip = $"Requires {platforms}, running on {current}. {reason}";
    }
}
