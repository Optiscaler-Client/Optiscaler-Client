// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using OptiscalerClient.Models;
using OptiscalerClient.Services.DlssNr;

namespace OptiscalerClient.Views;

/// <summary>
/// Avalonia-backed implementation of the UI seams declared by the DLSS-NR services. The owner is
/// always the Window passed by the service, cast back here where a real dialog can be shown.
/// </summary>
public sealed class ViewDialogService : IDialogService
{
    private readonly ILocalizationService _localization;

    public ViewDialogService(ILocalizationService? localization = null)
    {
        _localization = localization ?? new ResourceLocalizationService();
    }

    public async Task<bool> ShowNvngxPickerAsync(object? owner, Game game, string danielVersion, bool isModeB)
    {
        if (owner is not Window window) return false;

        var files = await window.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = _localization.GetString("TxtSetupNrPickNvngxTitle", "Select nvngx_dlssnr.dll"),
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("nvngx_dlssnr.dll") { Patterns = new[] { "nvngx_dlssnr.dll", "*.dll" } }
            }
        });
        if (files.Count == 0) return false;

        var path = files[0].Path.IsAbsoluteUri ? files[0].Path.LocalPath : files[0].TryGetLocalPath();
        if (string.IsNullOrEmpty(path)) return false;

        // The cache is machine-wide, so importing through a fresh service instance makes the file
        // available to the very instance that continues the install after this call returns.
        AppViewServices.CreateDlssNrService().ImportNvngxDlssNr(path);
        return true;
    }

    public async Task<DefenderExclusionDialogResult> ShowDefenderExclusionOfferAsync(
        object? owner, string title, string message, string confirmText, string thirdButtonText)
    {
        if (owner is not Window window)
            return new DefenderExclusionDialogResult(false, DefenderExclusionChoice.Cancel);

        var dialog = new ConfirmDialog(window, title, message,
            confirmText: confirmText, thirdButtonText: thirdButtonText);
        var confirmed = await dialog.ShowDialog<bool>(window);
        var choice = dialog.ThirdButtonClicked ? DefenderExclusionChoice.ThirdButton
            : confirmed ? DefenderExclusionChoice.Confirm
            : DefenderExclusionChoice.Cancel;
        return new DefenderExclusionDialogResult(choice == DefenderExclusionChoice.Confirm, choice);
    }
}

/// <summary>
/// Resource-backed <see cref="ILocalizationService"/>. A supplied resolver lets tests (and any
/// non-Avalonia host) exercise the same fallback path; otherwise resources come from the running
/// Application. Missing or unusable resources always fall back to the caller's English literal.
/// </summary>
public sealed class ResourceLocalizationService : ILocalizationService
{
    private readonly Func<string, object?>? _resolve;

    public ResourceLocalizationService(Func<string, object?>? resolve = null)
    {
        _resolve = resolve;
    }

    public string GetString(string key, string fallback)
    {
        try
        {
            if (_resolve != null)
                return _resolve(key)?.ToString() ?? fallback;

            return Application.Current?.TryFindResource(key, out var value) == true
                ? value?.ToString() ?? fallback
                : fallback;
        }
        catch (Exception)
        {
            return fallback;
        }
    }
}
