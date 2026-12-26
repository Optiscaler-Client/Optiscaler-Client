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
