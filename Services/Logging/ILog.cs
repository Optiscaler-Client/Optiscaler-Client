// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Services;

/// <summary>
/// Unified structured logging contract. Messages carry a severity and may carry a context tag
/// (for example "Install", rendered as <c>[Install]</c>) so reports can be filtered by subsystem.
/// </summary>
public interface ILog
{
    void Log(LogLevel level, string message, string? context = null);

    /// <summary>Lazy overload; the factory is only invoked when the logger accepts the entry.</summary>
    void Log(LogLevel level, Func<string> messageFactory, string? context = null);

    void Debug(string message, string? context = null) => Log(LogLevel.Debug, message, context);

    void Info(string message, string? context = null) => Log(LogLevel.Info, message, context);

    void Warn(string message, string? context = null) => Log(LogLevel.Warn, message, context);

    void Error(string message, string? context = null) => Log(LogLevel.Error, message, context);
}
