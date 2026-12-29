// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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
