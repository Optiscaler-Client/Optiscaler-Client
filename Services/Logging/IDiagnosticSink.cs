// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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
