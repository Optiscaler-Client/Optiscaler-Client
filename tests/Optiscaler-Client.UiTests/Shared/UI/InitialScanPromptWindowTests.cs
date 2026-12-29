// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using OptiscalerClient.Tests.Common;
using OptiscalerClient.Views;
using Xunit;

namespace OptiscalerClient.Tests.Shared.UI;

[Trait("OS", "Shared")]
public class InitialScanPromptWindowTests
{
    [AvaloniaFact]
    public void ItchToggle_ReflectsConfiguredScanSource()
    {
        using var isolated = new IsolatedComponentService();
        isolated.Service.Config.ScanSources.ScanItch = false;

        // Not shown: the constructor still loads the saved settings, and this dialog requires a
        // real owner window before it can safely be mapped.
        var window = new InitialScanPromptWindow(null!, isolated.Service);

        var toggle = window.FindControl<ToggleSwitch>("TglItch");
        toggle.Should().NotBeNull();
        toggle!.IsChecked.Should().BeFalse();
    }
}
