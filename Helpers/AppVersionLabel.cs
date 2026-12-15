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

using System;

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
