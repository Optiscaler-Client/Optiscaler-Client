// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Helpers;

/// <summary>Normalizes the different shapes of version labels used by release tags and assembly
/// metadata into a single comparable "x.y.z[-suffix]" string.</summary>
public static class AppVersionLabel
{
    private const string TagPrefix = "OptiscalerClient-";

    public static string Normalize(string? label)
    {
        var value = (label ?? string.Empty).Trim();

        // AssemblyInformationalVersion may carry a git hash after '+'.
        var plus = value.IndexOf('+');
        if (plus >= 0) value = value.Substring(0, plus);

        if (value.StartsWith(TagPrefix, StringComparison.OrdinalIgnoreCase))
            value = value.Substring(TagPrefix.Length);
        if (value.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            value = value.Substring(1);

        return value.Trim();
    }
}
