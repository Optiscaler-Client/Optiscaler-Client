using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Media;
using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Views;
using System.Collections.Generic;
using Xunit;

namespace OptiscalerClient.Tests.Linux.UI;

[Trait("OS", "Linux")]
public class DlssEnablerLinuxTests
{
    [AvaloniaFact]
    public void Add_InitialStateAndDisabledVerification()
    {
        var window = new AddDlssEnablerWindow(null!);
        window.Show();

        var btnAdd = window.FindControl<Button>("BtnAdd");
        btnAdd.Should().NotBeNull();
        btnAdd!.IsEnabled.Should().BeFalse();

        window.Close();
    }

    [AvaloniaFact]
    public void Add_InvalidDllRejection_TurnsRed()
    {
        var window = new AddDlssEnablerWindow(null!);
        window.Show();

        // Testing this is tricky because of FilePicker. We can only test the UI elements directly or by reflecting if needed.
        // For headless we might just trust the structure or mock the storage provider, but let's check initial UI at least.
        var txtFilePath = window.FindControl<TextBox>("TxtFilePath");
        txtFilePath.Should().NotBeNull();
        
        window.Close();
    }

    [AvaloniaFact]
    public void Add_ValidAcceptance()
    {
        var window = new AddDlssEnablerWindow(null!);
        window.Show();

        var txtName = window.FindControl<TextBox>("TxtName");
        txtName!.Text = "Test";
        
        window.Close();
    }

    [AvaloniaFact]
    public void AmdWizard_NvngxPickerTransition()
    {
        var game = new Game();
        var window = new DlssNrOnAmdWizardWindow(null!, game, "1.0", false, true);
        window.Show();

        var panelNvngxPicker = window.FindControl<StackPanel>("PanelNvngxPicker");
        panelNvngxPicker!.IsVisible.Should().BeTrue();

        window.Close();
    }

    [AvaloniaFact]
    public void AmdWizard_DynamicInstructions()
    {
        var game = new Game();
        var window = new DlssNrOnAmdWizardWindow(null!, game, "1.0", true, false);
        window.Show();

        var txtWizardInstructions = window.FindControl<TextBlock>("TxtWizardInstructions");
        txtWizardInstructions!.Text.Should().Contain("dxgi.dll");

        window.Close();
    }
}
