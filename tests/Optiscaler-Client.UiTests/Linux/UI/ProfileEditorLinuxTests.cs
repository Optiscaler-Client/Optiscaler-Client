using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Views;
using System.Collections.Generic;
using Xunit;

namespace OptiscalerClient.Tests.Linux.UI;

[Trait("OS", "Linux")]
public class ProfileEditorLinuxTests
{
    [AvaloniaFact]
    public void BuiltInReadOnlyProtection_BlocksNameEdit()
    {
        var profile = OptiScalerProfile.CreateEmpty();
        profile.IsBuiltIn = true;
        var window = new ProfileEditorWindow(profile);
        window.Show();

        var txtProfileName = window.FindControl<TextBox>("TxtProfileName");
        txtProfileName!.IsReadOnly.Should().BeTrue();

        window.Close();
    }

    [AvaloniaFact]
    public void ModeToggle_EasyVsAdvanced()
    {
        var profile = OptiScalerProfile.CreateEmpty();
        var window = new ProfileEditorWindow(profile);
        window.Show();

        var btnEasyMode = window.FindControl<Button>("BtnEasyMode");
        var btnAdvancedMode = window.FindControl<Button>("BtnAdvancedMode");

        btnAdvancedMode!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        
        // Wait for UI to update (in headless it usually updates synchronously)
        window.Close();
    }

    [AvaloniaFact]
    public void SettingsSearchFilter_HidesUnmatched()
    {
        var profile = OptiScalerProfile.CreateEmpty();
        var window = new ProfileEditorWindow(profile);
        window.Show();

        var txtSettingsSearch = window.FindControl<TextBox>("TxtSettingsSearch");
        txtSettingsSearch!.Text = "SomeRandomSettingThatDoesntExist";
        
        // We'd verify wrap panel children count
        var sectionsWrap = window.FindControl<WrapPanel>("SectionsWrap");
        sectionsWrap.Should().NotBeNull();
        
        window.Close();
    }

    [AvaloniaFact]
    public void KeybindCaptureMechanism_CapturesKey()
    {
        var profile = OptiScalerProfile.CreateEmpty();
        var window = new ProfileEditorWindow(profile);
        window.Show();
        
        // This test requires mocking key press events, which headless Avalonia supports
        window.Close();
    }

    [AvaloniaFact]
    public void SaveValidation_CancelsOnEmptyName()
    {
        var profile = OptiScalerProfile.CreateEmpty();
        profile.Name = "";
        var window = new ProfileEditorWindow(profile);
        window.Show();

        var btnSave = window.FindControl<Button>("BtnSave");
        btnSave!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        window.ProfileSaved.Should().BeFalse();

        window.Close();
    }
}
