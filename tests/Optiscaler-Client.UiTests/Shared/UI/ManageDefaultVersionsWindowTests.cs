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
public class ManageDefaultVersionsWindowTests
{
    [AvaloniaFact]
    public void ChannelButtons_SwitchTheActiveChannel()
    {
        using var isolated = new IsolatedComponentService();
        isolated.Service.Config.ShowExperimentalFeatures = false;

        var window = new ManageDefaultVersionsWindow(null!, isolated.Service);
        window.Show();

        var stable = window.FindControl<Button>("BtnOptiDefaultStable")!;
        var beta = window.FindControl<Button>("BtnOptiDefaultBeta")!;
        var nightly = window.FindControl<Button>("BtnOptiDefaultNightly")!;

        stable.Classes.Should().Contain("BtnPrimary");
        beta.Classes.Should().NotContain("BtnPrimary");

        beta.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        beta.Classes.Should().Contain("BtnPrimary");
        stable.Classes.Should().NotContain("BtnPrimary");

        nightly.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        nightly.Classes.Should().Contain("BtnPrimary");
        beta.Classes.Should().NotContain("BtnPrimary");

        window.Close();
    }

    [AvaloniaFact]
    public void InjectionMethod_LoadsSavedDefaultAndPersistsOnSave()
    {
        using var isolated = new IsolatedComponentService();
        isolated.Service.Config.ShowExperimentalFeatures = false;
        isolated.Service.Config.DefaultInjectionMethod = "version.dll";

        var window = new ManageDefaultVersionsWindow(null!, isolated.Service);
        window.Show();

        var injection = window.FindControl<ComboBox>("CmbDefaultInjectionMethod")!;
        var selectedTag = (injection.SelectedItem as ComboBoxItem)?.Tag as string;
        selectedTag.Should().Be("version.dll");

        var winmm = injection.Items.OfType<ComboBoxItem>()
            .FirstOrDefault(item => (item.Tag as string) == "winmm.dll");
        winmm.Should().NotBeNull();
        injection.SelectedItem = winmm;

        var save = window.FindControl<Button>("BtnSave");
        save.Should().NotBeNull();
        save!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        isolated.Service.Config.DefaultInjectionMethod.Should().Be("winmm.dll");
        var saved = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Path.Combine(isolated.Root, "config.json")));
        saved.RootElement.GetProperty("DefaultInjectionMethod").GetString().Should().Be("winmm.dll");
    }

    [AvaloniaFact]
    public void ChannelButtons_PersistSelectedChannelWhenSavingLatest()
    {
        using var isolated = new IsolatedComponentService();
        isolated.Service.Config.ShowExperimentalFeatures = false;
        isolated.Service.Config.AutoLatestOptiScalerDefault = true;

        var window = new ManageDefaultVersionsWindow(null!, isolated.Service);
        window.Show();

        window.FindControl<Button>("BtnOptiDefaultBeta")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var combo = window.FindControl<ComboBox>("CmbDefaultOptiScalerVersion")!;
        var autoItem = combo.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (i.Tag as string) == "auto");
        autoItem.Should().NotBeNull();
        combo.SelectedItem = autoItem;

        window.FindControl<Button>("BtnSave")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.Close();

        isolated.Service.Config.DefaultOptiScalerChannel.Should().Be("beta");
        var saved = System.Text.Json.JsonDocument.Parse(
            File.ReadAllText(Path.Combine(isolated.Root, "config.json")));
        saved.RootElement.GetProperty("DefaultOptiScalerChannel").GetString().Should().Be("beta");
    }
}
