// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Models;
using OptiscalerClient.Services;

namespace OptiscalerClient.Tests;

/// <summary>Small builders for commonly constructed test models.</summary>
internal static class TestModelFactories
{
    public static GpuInfo Gpu(
        GpuVendor vendor, string name, double memoryGb = 0, string? driverVersion = null) => new()
        {
            Vendor = vendor,
            Name = name,
            VideoMemoryBytes = (ulong)(memoryGb * 1024UL * 1024UL * 1024UL),
            DriverVersion = driverVersion ?? string.Empty
        };

    public static Game Game(
        string name,
        string installPath = "",
        GamePlatform platform = GamePlatform.Steam,
        string executablePath = "",
        string appId = "") => new()
        {
            Name = name,
            InstallPath = installPath,
            Platform = platform,
            ExecutablePath = executablePath,
            AppId = appId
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
