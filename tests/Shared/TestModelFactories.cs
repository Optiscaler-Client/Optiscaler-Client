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

using OptiscalerClient.Models;
using OptiscalerClient.Services;

namespace OptiscalerClient.Tests;

/// <summary>Small builders for commonly constructed test models.</summary>
internal static class TestModelFactories
{
    public static GpuInfo Gpu(GpuVendor vendor, string name, double memoryGb = 0) => new()
    {
        Vendor = vendor,
        Name = name,
        VideoMemoryBytes = (ulong)(memoryGb * 1024UL * 1024UL * 1024UL)
    };

    public static OptiScalerProfile Profile(
        string name, string description, params (string Section, string Key, string Value)[] settings)
    {
        var profile = new OptiScalerProfile { Name = name, Description = description };
        foreach (var (section, key, value) in settings)
        {
            if (!profile.IniSettings.TryGetValue(section, out var keys))
                profile.IniSettings[section] = keys = new Dictionary<string, string>();
            keys[key] = value;
        }
        return profile;
    }
}
