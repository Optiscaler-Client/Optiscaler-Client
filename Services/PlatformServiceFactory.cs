// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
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
               new XboxScanner(), new EaScanner(), new BattleNetScanner(), new UbisoftScanner(),
               new ItchScanner()]
            : [new SteamScanner(), new HeroicScanner(), new LutrisScanner(), new ItchScanner()];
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
            var psi = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
            psi.ArgumentList.Add(path);
            using var proc = Process.Start(psi);
        }

        public void OpenUrl(string url)
        {
            using var proc = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }

        // /select, highlights the file itself in the resulting Explorer window instead of just
        // opening its containing folder.
        public void OpenFolderAndSelect(string filePath)
        {
            if (!File.Exists(filePath)) { OpenFolder(Path.GetDirectoryName(filePath) ?? filePath); return; }
            var psi = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
            psi.ArgumentList.Add("/select,");
            psi.ArgumentList.Add(filePath);
            using var proc = Process.Start(psi);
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
                    using var proc = Process.Start(psi);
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
