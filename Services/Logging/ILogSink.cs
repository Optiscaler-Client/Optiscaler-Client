// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Services;

/// <summary>
/// Consumer of structured log entries. <see cref="AppLogger"/> fans every entry out to the
/// debug output, the rotating file, and any registered sinks (such as the in-app viewer).
/// </summary>
public interface ILogSink
{
    void Write(LogEntry entry);
}
