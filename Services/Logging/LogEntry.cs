// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Services;

/// <summary>Immutable entry fanned out to log sinks (debug output, file, in-app viewer).</summary>
public readonly record struct LogEntry(
    DateTimeOffset Timestamp,
    LogLevel Level,
    string Message,
    string? Context = null)
{
    public string LevelTag => Level switch
    {
        LogLevel.Debug => "DEBUG",
        LogLevel.Info => "INFO",
        LogLevel.Warn => "WARN",
        LogLevel.Error => "ERROR",
        _ => "INFO"
    };

    /// <summary>Full line written to the debug output and rotating log file.</summary>
    public string FormatLine() =>
        $"{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{LevelTag}] {Message}";

    /// <summary>Compact line shown in the in-app debug window.</summary>
    public string FormatCompact() =>
        $"[{Timestamp:HH:mm:ss.fff}] [{LevelTag}] {Message}";
}
