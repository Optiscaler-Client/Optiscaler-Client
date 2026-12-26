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

/// <summary>
/// Backwards-compatible diagnostic seam: it extends <see cref="ILog"/> with the original
/// untyped <c>Log(string)</c> overloads. The level-aware methods have default implementations
/// that route through those legacy overloads, so existing sinks (including headless test fakes)
/// keep compiling unchanged. Production uses <see cref="AppLogger"/> as the single implementation;
/// the legacy static paths all forward here.
/// </summary>
public interface IDiagnosticSink : ILog
{
    void Log(string message);

    void Log(Func<string> messageFactory);

    void ILog.Log(LogLevel level, string message, string? context)
    {
        Log(ApplyContext(message ?? string.Empty, context));
    }

    void ILog.Log(LogLevel level, Func<string> messageFactory, string? context)
    {
        Log(() => ApplyContext(messageFactory() ?? string.Empty, context));
    }

    private static string ApplyContext(string message, string? context)
    {
        if (string.IsNullOrWhiteSpace(context)) return message;
        var tag = $"[{context.Trim()}]";
        return message.StartsWith(tag, StringComparison.OrdinalIgnoreCase) ? message : $"{tag} {message}";
    }
}
