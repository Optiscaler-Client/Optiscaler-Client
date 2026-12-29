// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Services;

/// <summary>Default sink for code paths with no debug window (startup and headless tests).</summary>
public sealed class NullDiagnosticSink : IDiagnosticSink
{
    public static NullDiagnosticSink Instance { get; } = new();

    private NullDiagnosticSink()
    {
    }

    public void Log(string message)
    {
    }

    public void Log(Func<string> messageFactory)
    {
    }
}
