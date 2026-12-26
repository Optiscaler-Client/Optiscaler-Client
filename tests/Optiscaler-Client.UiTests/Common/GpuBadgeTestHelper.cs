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

using Avalonia;
using Avalonia.Controls;
using OptiscalerClient.Views;

namespace OptiscalerClient.Tests.Common;

/// <summary>
/// Language-independent polling for the MainWindow GPU badge. The badge first shows a localized
/// "detecting" string, so waiting on the English text breaks on machines with a saved UI language.
/// Resolve the current resource and/or wait for the fake GPU name instead.
/// </summary>
internal static class GpuBadgeTestHelper
{
    public static string ResourceText(string key, string fallback) =>
        Application.Current?.TryFindResource(key, out var value) == true && value is string text
            ? text
            : fallback;

    public static Task<TextBlock> WaitForGpuNameAsync(MainWindow window, string gpuName) =>
        WaitForGpuBadgeAsync(window, text => text.Contains(gpuName, StringComparison.Ordinal));

    public static async Task<TextBlock> WaitForGpuBadgeAsync(MainWindow window, Func<string, bool> isReady)
    {
        var deadline = Environment.TickCount64 + 10000;
        TextBlock? badge = null;
        while (Environment.TickCount64 < deadline)
        {
            badge = window.FindControl<TextBlock>("TxtGpuInfo");
            if (badge?.Text is { Length: > 0 } text && isReady(text))
                return badge;
            await Task.Delay(10);
        }
        var actual = badge?.Text ?? "<missing>";
        throw new TimeoutException($"GPU badge did not reach the expected state within 10s (last text: '{actual}').");
    }
}
