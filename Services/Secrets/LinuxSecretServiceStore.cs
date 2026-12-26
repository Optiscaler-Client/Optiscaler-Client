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
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace OptiscalerClient.Services;

/// <summary>
/// Linux Secret Service backend through the libsecret <c>secret-tool</c> CLI. Secrets are passed
/// via stdin/stdout (never argv), and any failure is surfaced so <see cref="FallbackSecretStore"/>
/// can switch to the owner-only file store.
/// </summary>
internal sealed class LinuxSecretServiceStore : ISecretStore
{
    private const string ServiceName = "OptiscalerClient";
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromSeconds(5);

    internal static bool IsAvailable()
    {
        if (!OperatingSystem.IsLinux()) return false;
        if (!IsExecutableOnPath("secret-tool")) return false;

        // Without a session bus secret-tool cannot reach the Secret Service collection; avoid
        // spawning it on headless/CI systems unless a session bus is actually present.
        var sessionBus = Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS");
        if (!string.IsNullOrWhiteSpace(sessionBus)) return true;
        var runtimeDir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        return !string.IsNullOrWhiteSpace(runtimeDir) &&
               File.Exists(Path.Combine(runtimeDir, "bus"));
    }

    private static bool IsExecutableOnPath(string executable)
    {
        var path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(path)) return false;
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                if (File.Exists(Path.Combine(directory, executable))) return true;
            }
            catch
            {
                // Ignore malformed PATH entries.
            }
        }
        return false;
    }

    public string? Get(string key)
    {
        var (exitCode, stdout, stderr) = Run(
            new[] { "lookup", "service", ServiceName, "key", key }, stdin: null);
        if (exitCode == 0)
        {
            var value = TrimTrailingNewline(stdout);
            return value.Length == 0 ? null : value;
        }
        if (exitCode == 1 && string.IsNullOrWhiteSpace(stderr)) return null;
        throw new IOException($"secret-tool lookup failed ({exitCode}): {stderr.Trim()}");
    }

    public void Set(string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            Delete(key);
            return;
        }

        var (exitCode, _, stderr) = Run(
            new[] { "store", "--label=OptiScalerClient", "service", ServiceName, "key", key },
            stdin: value);
        if (exitCode != 0)
            throw new IOException($"secret-tool store failed ({exitCode}): {stderr.Trim()}");
    }

    public void Delete(string key)
    {
        var (exitCode, _, stderr) = Run(
            new[] { "clear", "service", ServiceName, "key", key }, stdin: null);
        if (exitCode != 0 && !(exitCode == 1 && string.IsNullOrWhiteSpace(stderr)))
            throw new IOException($"secret-tool clear failed ({exitCode}): {stderr.Trim()}");
    }

    private static string TrimTrailingNewline(string value)
    {
        if (value.EndsWith('\n')) value = value[..^1];
        if (value.EndsWith('\r')) value = value[..^1];
        return value;
    }

    private static (int ExitCode, string StdOut, string StdErr) Run(string[] arguments, string? stdin)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "secret-tool",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
                throw new IOException("secret-tool could not be started.");
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            throw new IOException("secret-tool is not available.", ex);
        }

        try
        {
            if (stdin != null) process.StandardInput.Write(stdin);
            process.StandardInput.Close();

            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit((int)CommandTimeout.TotalMilliseconds))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* best effort */ }
                throw new TimeoutException("secret-tool timed out.");
            }
            Task.WaitAll(stdoutTask, stderrTask);
            return (process.ExitCode, stdoutTask.Result, stderrTask.Result);
        }
        finally
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { /* best effort */ }
        }
    }
}
