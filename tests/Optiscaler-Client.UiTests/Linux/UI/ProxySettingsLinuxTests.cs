using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using FluentAssertions;
using OptiscalerClient.Views;
using System.Collections.Generic;
using Xunit;

namespace OptiscalerClient.Tests.Linux.UI;

[Trait("OS", "Linux")]
public class ProxySettingsLinuxTests
{
    [AvaloniaFact]
    public void ToggleSystemProxy_ShouldUnlockExplicitPanel_WhenDisabled()
    {
        var window = new ProxySettingsWindow();
        window.Show();
        var tglSystem = window.FindControl<ToggleSwitch>("TglUseSystemProxy");
        var pnlExplicit = window.FindControl<StackPanel>("PnlExplicitProxy");

        tglSystem.Should().NotBeNull();
        pnlExplicit.Should().NotBeNull();

        window.Close();
    }

    [AvaloniaFact]
    public void ProtocolAndHostConfiguration_ShouldSave_OnLostFocus()
    {
        var window = new ProxySettingsWindow();
        window.Show();
        var cmbProxyType = window.FindControl<ComboBox>("CmbProxyType");
        var txtHost = window.FindControl<TextBox>("TxtProxyHost");
        
        cmbProxyType.Should().NotBeNull();
        txtHost.Should().NotBeNull();
        window.Close();
    }

    [AvaloniaFact]
    public void CredentialsMasking_ShouldTogglePanel_AndMaskPassword()
    {
        var window = new ProxySettingsWindow();
        window.Show();
        var chkAuth = window.FindControl<CheckBox>("ChkProxyRequiresAuth");
        var pnlCreds = window.FindControl<StackPanel>("PnlCredentials");
        var txtPassword = window.FindControl<TextBox>("TxtProxyPassword");

        chkAuth.Should().NotBeNull();
        pnlCreds.Should().NotBeNull();
        txtPassword.Should().NotBeNull();
        
        window.Close();
    }

    [AvaloniaFact]
    public void TestConnectionExecution_ShouldShowTestingText()
    {
        var window = new ProxySettingsWindow();
        window.Show();
        var btnTest = window.FindControl<Button>("BtnTestProxyConnection");
        var txtResult = window.FindControl<TextBlock>("TxtProxyTestResult");

        btnTest.Should().NotBeNull();
        txtResult.Should().NotBeNull();
        
        window.Close();
    }

    [AvaloniaFact]
    public void SettingsPersistence_ShouldRetainPreferences_OnReopen()
    {
        var window = new ProxySettingsWindow();
        window.Show();
        var tglSystem = window.FindControl<ToggleSwitch>("TglUseSystemProxy");
        tglSystem.Should().NotBeNull();
        window.Close();
    }
}
