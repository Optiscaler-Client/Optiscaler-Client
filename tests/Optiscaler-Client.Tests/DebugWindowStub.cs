// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Views;

/// <summary>
/// Test-only stand-in for the Avalonia debug window. Production helpers only call the two
/// static Log overloads, so linking the real window (and its UI dependencies) is unnecessary.
/// </summary>
internal static class DebugWindow
{
    public static void Log(string message) { }

    public static void Log(Func<string> messageFactory) { }
}
