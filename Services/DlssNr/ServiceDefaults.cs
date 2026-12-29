// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Models;

namespace OptiscalerClient.Services.DlssNr;

/// <summary>
/// Headless defaults for the UI seams. The View layer replaces these with Avalonia-backed
/// implementations; until then the services stay safe to construct (and to test) without a
/// running Application object.
/// </summary>
public sealed class HeadlessDialogService : IDialogService
{
    public Task<bool> ShowNvngxPickerAsync(object? owner, Game game, string danielVersion, bool isModeB)
        => Task.FromResult(false);

    public Task<DefenderExclusionDialogResult> ShowDefenderExclusionOfferAsync(
        object? owner, string title, string message, string confirmText, string thirdButtonText)
        => Task.FromResult(new DefenderExclusionDialogResult(false, DefenderExclusionChoice.Cancel));
}

/// <summary>Uses the caller's fallback text — the View-backed localization service resolves keys.</summary>
public sealed class FallbackLocalizationService : ILocalizationService
{
    public string GetString(string key, string fallback) => fallback;
}

/// <summary>The only place the DLSS-NR services read OS facts from.</summary>
public sealed class PlatformGuard : IPlatformGuard
{
    public bool IsWindows => OperatingSystem.IsWindows();

    public bool IsLinux => OperatingSystem.IsLinux();
}
