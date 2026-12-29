// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Services;

/// <summary>
/// Stable sink handed to every service at construction time. It forwards to whatever sink
/// <see cref="AppServices.UseDiagnostics"/> has wired, so services created before the UI adapter
/// (or reused across the whole process) still write diagnostics to the right place. Production
/// starts wired to <see cref="AppLogger.Shared"/>; tests can swap in a capturing sink.
/// </summary>
public sealed class ForwardingDiagnosticSink : IDiagnosticSink
{
    private IDiagnosticSink _target;

    public ForwardingDiagnosticSink(IDiagnosticSink? initialTarget = null)
    {
        _target = initialTarget ?? NullDiagnosticSink.Instance;
    }

    internal IDiagnosticSink Target
    {
        set => _target = value ?? NullDiagnosticSink.Instance;
    }

    public void Log(string message) => _target.Log(message);

    public void Log(Func<string> messageFactory) => _target.Log(messageFactory);

    public void Log(LogLevel level, string message, string? context = null) =>
        _target.Log(level, message, context);

    public void Log(LogLevel level, Func<string> messageFactory, string? context = null) =>
        _target.Log(level, messageFactory, context);
}
