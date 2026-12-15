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

using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;

namespace OptiscalerClient.Services;

/// <summary>
/// Central factory for platform-specific service implementations.
/// Callers obtain the correct implementation without scattering
/// <c>OperatingSystem.IsWindows()</c> guards throughout the codebase.
/// </summary>
public static class PlatformServiceFactory
{
    private static readonly Lazy<IPlatformCapabilities> _platformCapabilities = new(() => new PlatformCapabilities());

    /// <summary>Returns the cached capability snapshot; callers need no OS guards of their own.</summary>
    public static IPlatformCapabilities CreatePlatformCapabilities() => _platformCapabilities.Value;

    /// <summary>Returns the <see cref="IShellService"/> for the current OS.</summary>
    public static IShellService CreateShellService()
    {
        if (OperatingSystem.IsWindows())
            return new WindowsShellService();
        return new XdgShellService();
    }

    private static readonly Lazy<IGpuDetectionService?> _gpuDetectionService = new(() =>
    {
        if (OperatingSystem.IsWindows())
            return new WindowsGpuDetectionService();
        if (OperatingSystem.IsLinux())
            return new LinuxGpuDetectionService();
        return null;
    });

    /// <summary>Returns the cached <see cref="IGpuDetectionService"/> for the current OS,
    /// or <c>null</c> on unsupported platforms. The instance is created once and reused.</summary>
    public static IGpuDetectionService? CreateGpuDetectionService() => _gpuDetectionService.Value;

    /// <summary>Returns the ordered set of game scanners for the current OS. Windows uses the
    /// native launcher scanners; Linux uses Steam, Heroic and Lutris (no Windows registry).</summary>
    public static IScannerProvider CreateScannerProvider()
    {
        var isWindows = OperatingSystem.IsWindows();
        var descriptors = ScannerRegistry.CreateDescriptors(isWindows);
        IReadOnlyList<IGameScanner> scanners = isWindows
            ? [new SteamScanner(), new HeroicScanner(), new EpicScanner(), new GogScanner(),
               new XboxScanner(), new EaScanner(), new BattleNetScanner(), new UbisoftScanner()]
            : [new SteamScanner(), new HeroicScanner(), new LutrisScanner()];
        return new ScannerRegistry(descriptors, scanners);
    }

    /// <summary>Returns the <see cref="IGamepadDetectionService"/> for the current OS,
    /// or <c>null</c> on unsupported platforms.</summary>
    public static IGamepadDetectionService? CreateGamepadDetectionService()
    {
        if (OperatingSystem.IsWindows())
            return new WindowsGamepadDetectionService();
        if (OperatingSystem.IsLinux())
            return new LinuxGamepadDetectionService();
        return null;
    }

    /// <summary>Returns the dlssg_for_sm86 service on Windows, or <c>null</c> elsewhere — the mod is
    /// Windows-only, and callers hide its UI entirely when this is null.</summary>
    public static IDlssgSm86Service? CreateDlssgSm86Service()
    {
        if (OperatingSystem.IsWindows())
            return new DlssgSm86Service();
        return null;
    }

    // ── Private implementations ────────────────────────────────────────────

    [SupportedOSPlatform("windows")]
    private sealed class WindowsShellService : IShellService
    {
        public void OpenFolder(string path)
        {
            if (!Directory.Exists(path))
                Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"")
            {
                UseShellExecute = true
            });
        }

        public void OpenUrl(string url) =>
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

        // /select, highlights the file itself in the resulting Explorer window instead of just
        // opening its containing folder.
        public void OpenFolderAndSelect(string filePath)
        {
            if (!File.Exists(filePath)) { OpenFolder(Path.GetDirectoryName(filePath) ?? filePath); return; }
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{filePath}\"")
            {
                UseShellExecute = true
            });
        }
    }

    private sealed class XdgShellService : IShellService
    {
        private static readonly string[] _candidates = ["xdg-open", "/usr/bin/xdg-open", "open"];

        public void OpenFolder(string path)
        {
            if (!Directory.Exists(path))
                Directory.CreateDirectory(path);
            LaunchXdg(path);
        }

        // No universal "select this file" convention across Linux file managers — just open the
        // containing folder instead.
        public void OpenFolderAndSelect(string filePath) => OpenFolder(Path.GetDirectoryName(filePath) ?? filePath);

        public void OpenUrl(string url) => LaunchXdg(url);

        private static void LaunchXdg(string target)
        {
            foreach (var exe in _candidates)
            {
                try
                {
                    var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
                    psi.ArgumentList.Add(target);
                    Process.Start(psi);
                    return;
                }
                catch (System.ComponentModel.Win32Exception) { /* try next */ }
            }
            throw new System.InvalidOperationException(
                $"Could not find a suitable program to open '{target}'. " +
                $"Tried: {string.Join(", ", _candidates)}");
        }
    }
}
