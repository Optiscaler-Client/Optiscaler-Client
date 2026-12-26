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

using System;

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
