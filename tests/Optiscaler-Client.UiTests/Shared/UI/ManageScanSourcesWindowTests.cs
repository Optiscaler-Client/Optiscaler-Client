// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using FluentAssertions;
using OptiscalerClient.Tests.Common;
using OptiscalerClient.Views;
using Xunit;

namespace OptiscalerClient.Tests.Shared.UI;

[Trait("OS", "Shared")]
public class ManageScanSourcesWindowTests
{
    [AvaloniaFact]
    public void ItchToggle_ReflectsConfigAndPersistsOnSave()
    {
        using var isolated = new IsolatedComponentService();
        isolated.Service.Config.ScanSources.ScanItch = true;

        var window = new ManageScanSourcesWindow(null!, isolated.Service);
        window.Show();

        var toggle = window.FindControl<ToggleSwitch>("TglItch");
        toggle.Should().NotBeNull();
        toggle!.IsChecked.Should().BeTrue();

        toggle.IsChecked = false;
        var save = window.FindControl<Button>("BtnSave");
        save.Should().NotBeNull();
        save!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        isolated.Service.Config.ScanSources.ScanItch.Should().BeFalse();

        // Verify the change actually reached disk, not just the in-memory config object.
        var saved = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Path.Combine(isolated.Root, "config.json")));
        saved.RootElement.GetProperty("ScanSources").GetProperty("ScanItch").GetBoolean().Should().BeFalse();
    }

    [AvaloniaFact]
    public void PlatformSpecificSources_VisibilityMatchesCurrentOs()
    {
        using var isolated = new IsolatedComponentService();
        var window = new ManageScanSourcesWindow(null!, isolated.Service);

        var itch = window.FindControl<Border>("GridItch");
        var lutris = window.FindControl<Border>("GridLutris");
        var epic = window.FindControl<Border>("GridEpic");

        itch.Should().NotBeNull();
        itch!.IsVisible.Should().BeTrue("itch.io is available on every supported OS");
        lutris!.IsVisible.Should().Be(!OperatingSystem.IsWindows());
        epic!.IsVisible.Should().Be(OperatingSystem.IsWindows());
    }
}
