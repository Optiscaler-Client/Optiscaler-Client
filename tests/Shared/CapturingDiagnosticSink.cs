// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Services;

namespace OptiscalerClient.Tests;

/// <summary>Thread-safe in-memory <see cref="IDiagnosticSink"/> for tests that inspect log lines.</summary>
internal sealed class CapturingDiagnosticSink : IDiagnosticSink
{
    private readonly object _lock = new();
    private readonly List<string> _messages = new();

    public IReadOnlyList<string> Messages
    {
        get { lock (_lock) return _messages.ToArray(); }
    }

    public void Log(string message)
    {
        lock (_lock) _messages.Add(message);
    }

    public void Log(Func<string> messageFactory) => Log(messageFactory());

    public bool Contains(string fragment) =>
        Messages.Any(m => m.Contains(fragment, StringComparison.OrdinalIgnoreCase));
}
