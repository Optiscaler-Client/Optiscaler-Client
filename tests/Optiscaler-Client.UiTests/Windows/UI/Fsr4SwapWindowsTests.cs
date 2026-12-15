using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using FluentAssertions;
using OptiscalerClient.Views;
using System.Collections.Generic;
using Xunit;

namespace OptiscalerClient.Tests.Windows.UI;

[Trait("OS", "Windows")]
public class Fsr4SwapWindowsTests
{
    [AvaloniaFact]
    public void Fsr4SwapOptionsWindow_AskEveryTime_DefaultsToTrue_AndDisablesList()
    {
        var window = new Fsr4SwapOptionsWindow(null!, true, new List<string>());
        window.Show();

        var rbAsk = window.FindControl<RadioButton>("RbAskEveryTime");
        var pnlContainer = window.FindControl<Border>("PnlDefaultFilesContainer");

        rbAsk.Should().NotBeNull();
        pnlContainer.Should().NotBeNull();

        rbAsk!.IsChecked.Should().BeTrue();
        pnlContainer!.IsVisible.Should().BeFalse();

        window.Close();
    }

    [AvaloniaFact]
    public void Fsr4SwapOptionsWindow_ChooseDefaults_EnablesList_AndSavesSelection()
    {
        var window = new Fsr4SwapOptionsWindow(null!, false, new List<string> { "Upscaler" });
        window.Show();

        var rbDefaults = window.FindControl<RadioButton>("RbChooseDefaults");
        var pnlContainer = window.FindControl<Border>("PnlDefaultFilesContainer");
        var btnSave = window.FindControl<Button>("BtnSave");

        rbDefaults.Should().NotBeNull();
        pnlContainer.Should().NotBeNull();
        btnSave.Should().NotBeNull();

        rbDefaults!.IsChecked.Should().BeTrue();
        pnlContainer!.IsVisible.Should().BeTrue();

        // Simulate clicking save
        btnSave!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        window.AskEveryTime.Should().BeFalse();
        window.SelectedFileKeys.Should().Contain("Upscaler");

        window.Close();
    }
}
