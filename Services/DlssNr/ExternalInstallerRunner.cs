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
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using OptiscalerClient.Helpers;

namespace OptiscalerClient.Services.DlssNr;

/// <summary>
/// Drives danielblnc's external installer: hidden/headless prompt automation and the GUI variant
/// that just watches for the weights marker. No Avalonia window is ever constructed or shown.
/// </summary>
public sealed class ExternalInstallerRunner : IExternalInstallerRunner
{
    private readonly IDiagnosticSink _log;
    private readonly IPlatformGuard _platform;

    public ExternalInstallerRunner(IDiagnosticSink log, IPlatformGuard platform)
    {
        _log = log ?? NullDiagnosticSink.Instance;
        _platform = platform ?? new PlatformGuard();
    }

    public async Task<ExternalInstallerResult> RunAutomatedInstallAsync(
        string stagedExe,
        string gameDir,
        string markerPath,
        bool isModeB,
        string? expectedExeFileName,
        Func<Task<bool>> tryFinishInstall,
        CancellationToken cancellationToken = default)
    {
        Process? proc;
        try
        {
            proc = Process.Start(new ProcessStartInfo
            {
                FileName = stagedExe,
                WorkingDirectory = gameDir,
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            });
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 740) // ERROR_ELEVATION_REQUIRED
        {
            _log.Log("[SetupNr] Automated install needs admin rights (the game folder requires elevation) — can't run headlessly.");
            return ExternalInstallerResult.RequiresElevation;
        }
        catch (Exception ex)
        {
            _log.Log($"[SetupNr] Could not start automated install: {ex.Message}");
            return ExternalInstallerResult.Failed;
        }
        if (proc == null) return ExternalInstallerResult.Failed;

        using var process = proc;
        SafeFireAndForget.Run(() => DrainStderrAsync(process, _log), context: nameof(RunAutomatedInstallAsync));

        // Completed once both prompts are answered (true) or a failure is detected (false) —
        // DriveInstallerAsync itself keeps running past that point purely to keep draining stdout
        // so the child never blocks on a full pipe buffer, all the way until this method kills it.
        var promptsAnswered = new TaskCompletionSource<bool>();
        SafeFireAndForget.Run(() => DriveInstallerAsync(process, isModeB, expectedExeFileName, promptsAnswered, _log), context: nameof(RunAutomatedInstallAsync));

        bool success;
        try
        {
            bool answered = await promptsAnswered.Task.WaitAsync(cancellationToken);
            if (!answered)
            {
                success = false;
            }
            else
            {
                var deadline = DateTime.UtcNow + TimeSpan.FromMinutes(15);
                success = false;
                while (DateTime.UtcNow < deadline)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (File.Exists(markerPath)) { success = true; break; }
                    if (process.HasExited) { success = File.Exists(markerPath); break; }
                    await Task.Delay(500, cancellationToken);
                }
            }
        }
        catch (OperationCanceledException)
        {
            _log.Log("[SetupNr] Automated install cancelled.");
            success = false;
        }
        finally
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { /* best effort */ }
        }

        return success && await tryFinishInstall()
            ? ExternalInstallerResult.Success
            : ExternalInstallerResult.Failed;
    }

    public async Task<bool> RunGuiInstallAsync(
        string stagedExe,
        string gameDir,
        string markerPath,
        bool canLaunchDirectly,
        Func<Task<bool>> tryFinishInstall,
        CancellationToken cancellationToken = default)
    {
        var launched = false;
        if (canLaunchDirectly)
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = stagedExe, UseShellExecute = true, WorkingDirectory = gameDir })?.Dispose();
                launched = true;
            }
            catch (Exception ex)
            {
                _log.Log($"[SetupNr] Could not launch the installer directly, opening its folder instead: {ex.Message}");
            }
        }
        if (!launched) PlatformServiceFactory.CreateShellService().OpenFolderAndSelect(stagedExe);

        var processName = Path.GetFileNameWithoutExtension(stagedExe);
        (long, DateTime)? lastMarker = null;
        var seenRunning = false;
        var start = DateTime.UtcNow;
        // 30 min overall cap, 10 min for the user to start it from the opened folder.
        while (DateTime.UtcNow - start < TimeSpan.FromMinutes(30))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                _log.Log("[SetupNr] GUI install wait cancelled.");
                return false;
            }
            try { await Task.Delay(1000, cancellationToken); }
            catch (OperationCanceledException)
            {
                _log.Log("[SetupNr] GUI install wait cancelled.");
                return false;
            }

            // Finish only once the weights file is unchanged across two polls: it is cached as
            // Mode B output, and the installer is still writing (and copying the proxy DLL) for
            // a moment after the file first appears.
            var info = new FileInfo(markerPath);
            (long, DateTime)? marker = info.Exists ? (info.Length, info.LastWriteTimeUtc) : null;
            if (marker != null && marker == lastMarker && await tryFinishInstall())
                return true;
            lastMarker = marker;

            var procs = Process.GetProcessesByName(processName);
            var running = procs.Length > 0;
            foreach (var p in procs) p.Dispose();
            if (running) seenRunning = true;
            else if (seenRunning || DateTime.UtcNow - start > TimeSpan.FromMinutes(10))
                return await tryFinishInstall();
        }
        _log.Log("[SetupNr] Timed out waiting for danielblnc's installer.");
        return false;
    }

    private enum AutomationStage { WaitFolder, WaitDllName, Draining }

    /// <summary>Answers the known prompts, then just keeps draining stdout (see the class notes —
    /// no more input is ever needed after the DLL-name prompt, but something still has to keep
    /// reading so the child doesn't block on a full pipe buffer once weight conversion starts
    /// printing progress). Runs until the process exits or the caller kills it.</summary>
    private static async Task DriveInstallerAsync(
        Process proc, bool isModeB, string? expectedExeFileName,
        TaskCompletionSource<bool> promptsAnswered, IDiagnosticSink log)
    {
        var stage = AutomationStage.WaitFolder;
        var buffer = new StringBuilder();
        var charBuf = new char[512];
        var stageDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
        Task<int>? pendingRead = null;

        void Fail()
        {
            try { if (!proc.HasExited) proc.Kill(entireProcessTree: true); } catch { /* best effort */ }
            promptsAnswered.TrySetResult(false);
        }

        try
        {
            while (stage != AutomationStage.Draining)
            {
                if (proc.HasExited) { Fail(); return; }

                pendingRead ??= proc.StandardOutput.ReadAsync(charBuf, 0, charBuf.Length);
                if (await Task.WhenAny(pendingRead, Task.Delay(500)) == pendingRead)
                {
                    int n = await pendingRead;
                    pendingRead = null;
                    if (n <= 0) { Fail(); return; }
                    var chunk = new string(charBuf, 0, n);
                    log.Log($"[SetupNr] {chunk}");
                    buffer.Append(chunk);
                }

                switch (stage)
                {
                    case AutomationStage.WaitFolder:
                        if (buffer.ToString().Contains("Use this folder?", StringComparison.OrdinalIgnoreCase))
                        {
                            await proc.StandardInput.WriteLineAsync("y");
                            await proc.StandardInput.FlushAsync();
                            buffer.Clear();
                            stage = AutomationStage.WaitDllName;
                            stageDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
                        }
                        else if (DateTime.UtcNow > stageDeadline) { Fail(); return; }
                        break;

                    case AutomationStage.WaitDllName:
                        var pending = buffer.ToString();
                        // Only asked when the folder has more than one executable in it (e.g.
                        // Cyberpunk 2077's bin\x64 also has REDEngineErrorReporter.exe) — never
                        // guaranteed to appear, so this must not be its own strict stage between
                        // WaitFolder and the DLL-name prompt, just an optional detour handled here.
                        // Only asked when the installer finds no AMD GPU. That happens on a
                        // perfectly supported card whenever OptiScaler is already installed in
                        // this folder with spoofing on: dlssnr_on_amd_setup.exe imports dxgi.dll
                        // and runs from the game directory, so Windows resolves it to
                        // OptiScaler's proxy instead of System32's, and the setup's DXGI adapter
                        // enumeration returns the spoofed NVIDIA card. Unanswered, this stage
                        // just timed out and killed the installer. Answering "y" is right: the
                        // client has already checked the real GPU before offering the mod at all.
                        if (pending.Contains("Install anyway?", StringComparison.OrdinalIgnoreCase))
                        {
                            log.Log("[SetupNr] Installer reported no AMD GPU (OptiScaler spoofing in this folder) — confirming install");
                            await proc.StandardInput.WriteLineAsync("y");
                            await proc.StandardInput.FlushAsync();
                            buffer.Clear();
                            stageDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
                        }
                        else if (pending.Contains("Which one is the game?", StringComparison.OrdinalIgnoreCase))
                        {
                            var choice = PickGameExecutableChoice(pending, expectedExeFileName);
                            log.Log($"[SetupNr] Multiple executables found, choosing: '{choice}'");
                            await proc.StandardInput.WriteLineAsync(choice);
                            await proc.StandardInput.FlushAsync();
                            buffer.Clear();
                            stageDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
                        }
                        else if (pending.Contains("Press Enter to accept", StringComparison.OrdinalIgnoreCase))
                        {
                            await proc.StandardInput.WriteLineAsync(isModeB ? "dbghelp" : "");
                            await proc.StandardInput.FlushAsync();
                            promptsAnswered.TrySetResult(true);
                            stage = AutomationStage.Draining;
                        }
                        else if (DateTime.UtcNow > stageDeadline) { Fail(); return; }
                        break;
                }
            }

            // No more prompts to answer — just keep the pipe from backing up until
            // RunAutomatedInstallAsync kills the process (weights found or overall timeout).
            while (!proc.HasExited)
            {
                int n = await proc.StandardOutput.ReadAsync(charBuf, 0, charBuf.Length);
                if (n <= 0) break;
                log.Log($"[SetupNr] {new string(charBuf, 0, n)}");
            }
        }
        catch
        {
            // Process was killed out from under this read (the normal way this loop ends once
            // RunAutomatedInstallAsync is satisfied) or exited/closed its pipes — nothing to do.
        }
        finally
        {
            // Never leave the waiter hanging if this driver dies unexpectedly before answering
            // or reporting failure (e.g. a StandardOutput access failure).
            promptsAnswered.TrySetResult(false);
        }
    }

    /// <summary>Picks which numbered executable to answer "Which one is the game?" with, by
    /// elimination so this can never get stuck waiting on a choice with no clearly-right answer:
    /// (1) exact filename match, (2) the installer's own default, (3) first listed option,
    /// (4) a blank line — always answers something.</summary>
    public static string PickGameExecutableChoice(string promptText, string? expectedExeFileName)
    {
        var options = Regex.Matches(promptText, @"^\s*\[(\d+)\]\s+(\S+)", RegexOptions.Multiline);

        if (!string.IsNullOrEmpty(expectedExeFileName))
        {
            foreach (Match m in options)
                if (string.Equals(m.Groups[2].Value, expectedExeFileName, StringComparison.OrdinalIgnoreCase))
                    return m.Groups[1].Value;
        }

        if (Regex.IsMatch(promptText, @"Press Enter for \[\d+\]", RegexOptions.IgnoreCase)) return "";

        return options.Count > 0 ? options[0].Groups[1].Value : "";
    }

    /// <summary>Continuously drains stderr for the process's whole lifetime — not for prompt
    /// matching (the installer's prompts are all on stdout), just so the OS pipe buffer never
    /// fills up and blocks the child.</summary>
    private static async Task DrainStderrAsync(Process proc, IDiagnosticSink log)
    {
        var buf = new char[512];
        try
        {
            while (!proc.HasExited)
            {
                int n = await proc.StandardError.ReadAsync(buf, 0, buf.Length);
                if (n <= 0) break;
                log.Log($"[SetupNr:err] {new string(buf, 0, n)}");
            }
        }
        catch { /* process likely exited/disposed */ }
    }
}
