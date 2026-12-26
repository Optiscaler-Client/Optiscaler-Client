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

namespace OptiscalerClient.Services;

/// <summary>
/// The single logging implementation. Every entry is masked, formatted, written to debug output
/// and the rotating file under <c>&lt;AppData&gt;/logs/</c>, then fanned out to registered sinks
/// (the in-app debug window is one such sink). This is the only production type allowed to call
/// <see cref="Debug.WriteLine(string)"/>.
/// </summary>
public sealed class AppLogger : IDiagnosticSink
{
    public const string DefaultFileName = "optiscaler-client.log";
    public const long DefaultMaxFileBytes = 1_000_000;
    public const int DefaultMaxRetainedFiles = 5;

    private static readonly Lazy<AppLogger> SharedInstance = new(CreateDefault);

    /// <summary>Process-wide logger writing to the app data <c>logs/</c> directory.</summary>
    public static AppLogger Shared => SharedInstance.Value;

    private readonly object _sync = new();
    private readonly List<ILogSink> _sinks = new();
    private readonly RotatingLogFile? _file;
    private readonly bool _writeToDebug;

    public AppLogger(
        string? logDirectory,
        long maxFileBytes = DefaultMaxFileBytes,
        int maxRetainedFiles = DefaultMaxRetainedFiles,
        bool writeToDebug = true,
        string fileName = DefaultFileName)
    {
        if (!string.IsNullOrWhiteSpace(logDirectory))
            _file = new RotatingLogFile(logDirectory, fileName, maxFileBytes, maxRetainedFiles);
        _writeToDebug = writeToDebug;
    }

    private static AppLogger CreateDefault()
    {
        try
        {
            var directory = Path.Combine(AppPaths.GetAppDataRoot(), "logs");
            return new AppLogger(directory);
        }
        catch
        {
            // In-memory/debug-only fallback if the app data root cannot be resolved at all.
            return new AppLogger(null);
        }
    }

    public void AddSink(ILogSink sink)
    {
        if (sink is null) return;
        lock (_sync)
        {
            if (!_sinks.Contains(sink)) _sinks.Add(sink);
        }
    }

    public void RemoveSink(ILogSink sink)
    {
        if (sink is null) return;
        lock (_sync)
        {
            _sinks.Remove(sink);
        }
    }

    public void Debug(string message, string? context = null) => Log(LogLevel.Debug, message, context);

    public void Info(string message, string? context = null) => Log(LogLevel.Info, message, context);

    public void Warn(string message, string? context = null) => Log(LogLevel.Warn, message, context);

    public void Error(string message, string? context = null) => Log(LogLevel.Error, message, context);

    // Legacy diagnostic-sink overloads: treated as informational entries so existing callers
    // keep working through the same masking/file/sink pipeline.
    public void Log(string message) => Log(LogLevel.Info, message, null);

    public void Log(Func<string> messageFactory) => Log(LogLevel.Info, messageFactory, null);

    public void Log(LogLevel level, string message, string? context = null) =>
        WriteEntry(level, message ?? string.Empty, context);

    public void Log(LogLevel level, Func<string> messageFactory, string? context = null)
    {
        if (messageFactory is null) return;

        string message;
        try
        {
            message = messageFactory() ?? string.Empty;
        }
        catch (Exception ex)
        {
            WriteEntry(LogLevel.Error, $"Log message factory failed: {ex.Message}", context ?? "Log");
            return;
        }

        WriteEntry(level, message, context);
    }

    private void WriteEntry(LogLevel level, string message, string? context)
    {
        try
        {
            var masked = SensitiveDataMasker.Mask(message);
            var normalizedContext = string.IsNullOrWhiteSpace(context) ? null : context.Trim();
            if (normalizedContext is not null)
            {
                var tag = $"[{normalizedContext}]";
                if (!masked.StartsWith(tag, StringComparison.OrdinalIgnoreCase))
                    masked = $"{tag} {masked}";
            }

            var entry = new LogEntry(DateTimeOffset.Now, level, masked, normalizedContext);
            var line = entry.FormatLine();

            if (_writeToDebug)
            {
                try { System.Diagnostics.Debug.WriteLine(line); }
                catch { /* logging must never throw */ }
            }

            _file?.WriteLine(line);

            ILogSink[] sinks;
            lock (_sync)
            {
                sinks = _sinks.ToArray();
            }

            foreach (var sink in sinks)
            {
                try { sink.Write(entry); }
                catch { /* one faulty consumer must not break logging or other sinks */ }
            }
        }
        catch
        {
            // Logging must never throw to callers.
        }
    }
}
