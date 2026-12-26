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
using System.IO;

namespace OptiscalerClient.Services;

/// <summary>
/// Minimal delegate seam for the two services whose source files are linked verbatim into the
/// BCL-only unit-test assembly (BackupStoreService and SteamLaunchOptionsService). Those files
/// cannot reference the app's IDiagnosticSink type, but they must not reference a UI window either.
/// AppServices wires these delegates to the shared IDiagnosticSink at startup; in the test assembly
/// they stay no-ops, exactly like NullDiagnosticSink.
/// </summary>
public static class ServiceLog
{
    private static Action<string>? _log;
    private static Action<Func<string>>? _logLazy;

    internal static void Use(Action<string> log, Action<Func<string>> logLazy)
    {
        _log = log;
        _logLazy = logLazy;
    }

    public static void Log(string message) => _log?.Invoke(message);

    public static void Log(Func<string> messageFactory) => _logLazy?.Invoke(messageFactory);
}

/// <summary>
/// Resolves the app's per-user data directory (config, games.json, backups, cache, logs).
/// On Windows this is %AppData%\OptiscalerClient. On Linux, SpecialFolder.ApplicationData
/// already maps to $XDG_CONFIG_HOME (or ~/.config as fallback) via the .NET runtime, but if
/// neither HOME nor XDG_CONFIG_HOME is set (e.g. a minimal/headless environment) it can come
/// back empty, silently turning the path relative to the current directory. This centralizes
/// that resolution with an explicit fallback instead of every caller repeating the same logic.
/// </summary>
public static class AppPaths
{
    private static readonly object _lock = new();
    private static volatile string? _cachedRoot;

    /// <summary>
    /// Pure path decision, separated from environment/directory side effects so every fallback
    /// branch can be verified without touching the real user profile.
    /// </summary>
    internal static string ResolveAppDataRoot(
        string? overrideRoot, string appData, string? xdgConfigHome, string? home, string baseDirectory)
    {
        if (!string.IsNullOrWhiteSpace(overrideRoot))
            return overrideRoot;

        if (string.IsNullOrEmpty(appData))
        {
            appData = !string.IsNullOrEmpty(xdgConfigHome) ? xdgConfigHome
                    : !string.IsNullOrEmpty(home) ? Path.Combine(home, ".config")
                    : baseDirectory;
        }

        return Path.Combine(appData, "OptiscalerClient");
    }

    /// <summary>
    /// Creates a freshly minted, owner-only (0700 on Unix) directory under the system temp root for
    /// staging/fallbacks. CreateTempSubdirectory creates the directory atomically with a random name
    /// and 0700 permissions, avoiding predictable shared paths an attacker could pre-create.
    /// </summary>
    public static string GetPrivateTempDirectory(string childName)
    {
        if (string.IsNullOrWhiteSpace(childName) ||
            childName.IndexOfAny(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }) >= 0 ||
            childName is "." or "..")
            throw new ArgumentException("Invalid private temp child directory name.", nameof(childName));

        var root = Directory.CreateTempSubdirectory("OptiscalerClient-").FullName;
        var dir = Path.Combine(root, childName);
        Directory.CreateDirectory(dir);
        if (!OperatingSystem.IsWindows())
        {
            // CreateTempSubdirectory creates the root at 0700; tighten the child to match and let
            // any failure surface instead of silently accepting an insecure directory.
            var mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
            File.SetUnixFileMode(root, mode);
            File.SetUnixFileMode(dir, mode);
        }
        return dir;
    }

    public static string GetAppDataRoot()
    {
        var cached = _cachedRoot;
        if (cached != null) return cached;

        lock (_lock)
        {
            cached = _cachedRoot;
            if (cached != null) return cached;

            // Escape hatch for automated tests, which otherwise read and write the real user's
            // config.json and Backups\ — that clobbers their settings and makes tests depend on, and
            // interfere with, each other's leftovers. Unset in normal use.
            var overrideRoot = Environment.GetEnvironmentVariable("OPTISCALER_CLIENT_APPDATA");
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var xdgConfigHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            var home = Environment.GetEnvironmentVariable("HOME");

            var dir = ResolveAppDataRoot(overrideRoot, appData, xdgConfigHome, home, AppContext.BaseDirectory);
            try
            {
                Directory.CreateDirectory(dir);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Read-only/install-dir fallback must not crash startup. Use a per-user,
                // owner-only temp directory rather than a predictable shared /tmp path.
                dir = GetPrivateTempDirectory("appdata");
            }

            _cachedRoot = dir;
            return dir;
        }
    }
}
