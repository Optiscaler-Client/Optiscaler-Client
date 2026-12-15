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

using System.Threading.Tasks;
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
