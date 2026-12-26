// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Models;

/// <summary>
/// Bookkeeping for the "update available" prompt so it is shown once per version.
/// </summary>
public sealed class UpdateNotificationState
{
    public string? LastNotifiedUpdateVersion { get; set; } = null;
    public bool UpdateNotificationDismissed { get; set; } = true;
}

/// <summary>
/// Startup migration/update bookkeeping. These are stamps, not user preferences.
/// </summary>
public sealed class MigrationState
{
    public string? LastMigratedAppVersion { get; set; } = null;
    public string? LastSeenAppVersion { get; set; } = null;
    public bool HasSeenQuickTour { get; set; } = false;
    public DateTime? LastApiCheckTime { get; set; } = null;
    public DateTime? LastCompatListCheckTime { get; set; } = null;
    public DateTime? LastRenodxModsCheckTime { get; set; } = null;
    public UpdateNotificationState Notifications { get; set; } = new();

    public string? LastNotifiedUpdateVersion
    {
        get => Notifications.LastNotifiedUpdateVersion;
        set => Notifications.LastNotifiedUpdateVersion = value;
    }

    public bool UpdateNotificationDismissed
    {
        get => Notifications.UpdateNotificationDismissed;
        set => Notifications.UpdateNotificationDismissed = value;
    }
}
