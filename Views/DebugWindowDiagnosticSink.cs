// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Services;

namespace OptiscalerClient.Views;

/// <summary>
/// Legacy Views-side adapter retained for API compatibility. Both legacy static paths now
/// forward to <see cref="AppLogger.Shared"/>; <see cref="DebugWindow"/> itself is just a sink.
/// </summary>
public sealed class DebugWindowDiagnosticSink : IDiagnosticSink
{
    public void Log(string message) => AppLogger.Shared.Info(message);

    public void Log(Func<string> messageFactory) => AppLogger.Shared.Log(LogLevel.Info, messageFactory);

    public void Log(LogLevel level, string message, string? context = null) =>
        AppLogger.Shared.Log(level, message, context);

    public void Log(LogLevel level, Func<string> messageFactory, string? context = null) =>
        AppLogger.Shared.Log(level, messageFactory, context);
}
