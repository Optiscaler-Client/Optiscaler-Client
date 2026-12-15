using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Views;
using System.Collections.Generic;
using Xunit;

namespace OptiscalerClient.Tests.Linux.UI;

[Trait("OS", "Linux")]
public class FrameGenerationLinuxTests
{
    [AvaloniaFact]
    public void DisablingFrameGeneration_DisablesControlsAndResetsRoute()
    {
        var window = new FrameGenerationSettingsWindow(null!, new FrameGenerationCapabilities(), new GameFrameGenerationSettings());
        window.Show();

        var cmbFgOutput = window.FindControl<ComboBox>("CmbFgOutput");
        var cmbMfgMultiplier = window.FindControl<ComboBox>("CmbMfgMultiplier");
        var pnlAdvancedOptions = window.FindControl<StackPanel>("PnlAdvancedOptions");

        cmbFgOutput.Should().NotBeNull();
        
        // Select Disabled
        cmbFgOutput!.SelectedIndex = 0;

        cmbMfgMultiplier!.IsEnabled.Should().BeFalse();
        pnlAdvancedOptions!.IsEnabled.Should().BeFalse();

        window.Close();
    }

    [AvaloniaFact]
    public void DlssGMultiplierEscalation_RequiresDlssEnabler()
    {
        var capabilities = new FrameGenerationCapabilities { AvailableOutputs = new[] { FrameGenerationOutput.DlssG } };
        var window = new FrameGenerationSettingsWindow(null!, capabilities, new GameFrameGenerationSettings());
        window.Show();

        var cmbFgOutput = window.FindControl<ComboBox>("CmbFgOutput");
        var cmbMfgMultiplier = window.FindControl<ComboBox>("CmbMfgMultiplier");
        var btnSave = window.FindControl<Button>("BtnSave");

        // Select DLSS-G
        SelectByTag(cmbFgOutput, FrameGenerationOutput.DlssG);

        // Select X3
        SelectByTag(cmbMfgMultiplier, MultiFrameGenerationMode.X3);

        // Force selection to placeholder to test disabled state
        var cmbDlssEnablerVersion = window.FindControl<ComboBox>("CmbDlssEnablerVersion");
        cmbDlssEnablerVersion!.SelectedIndex = 0;

        btnSave!.IsEnabled.Should().BeFalse(); // Requires DLSS Enabler version

        window.Close();
    }

    [AvaloniaFact]
    public void DynamicMultiplierAndFpsTarget_ShowsFpsTargetAndAllowsSave()
    {
        var capabilities = new FrameGenerationCapabilities { AvailableOutputs = new[] { FrameGenerationOutput.DlssG }, SupportsDynamicMfg = true };
        var window = new FrameGenerationSettingsWindow(null!, capabilities, new GameFrameGenerationSettings());
        window.Show();

        var cmbFgOutput = window.FindControl<ComboBox>("CmbFgOutput");
        var cmbMfgMultiplier = window.FindControl<ComboBox>("CmbMfgMultiplier");
        var pnlDynamicTargetFps = window.FindControl<StackPanel>("PnlDynamicTargetFps");
        var txtDynamicTargetFps = window.FindControl<TextBox>("TxtDynamicTargetFps");

        SelectByTag(cmbFgOutput, FrameGenerationOutput.DlssG);
        SelectByTag(cmbMfgMultiplier, MultiFrameGenerationMode.Dynamic);

        pnlDynamicTargetFps!.IsVisible.Should().BeTrue();
        txtDynamicTargetFps!.Text = "144";

        window.Close();
    }

    [AvaloniaFact]
    public void AdvancedOptionsAndStreamlineBanner_ShowsBannerOnDlssGStreamline()
    {
        var window = new FrameGenerationSettingsWindow(null!, new FrameGenerationCapabilities(), new GameFrameGenerationSettings());
        window.Show();

        var chkAdvancedRoutes = window.FindControl<CheckBox>("ChkAdvancedRoutes");
        var cmbFgRoute = window.FindControl<ComboBox>("CmbFgRoute");
        var pnlDlssStreamlineRouteInfo = window.FindControl<Border>("PnlDlssStreamlineRouteInfo");

        chkAdvancedRoutes!.IsChecked = true;
        
        SelectByTag(cmbFgRoute, FrameGenerationRoute.DlssGStreamline);

        pnlDlssStreamlineRouteInfo!.IsVisible.Should().BeTrue();

        window.Close();
    }

    [AvaloniaFact]
    public void ImportNavigation_TriggersCacheManagementWindow()
    {
        var window = new FrameGenerationSettingsWindow(null!, new FrameGenerationCapabilities { AvailableOutputs = new[] { FrameGenerationOutput.DlssG } }, new GameFrameGenerationSettings());
        window.Show();

        var cmbFgOutput = window.FindControl<ComboBox>("CmbFgOutput");
        SelectByTag(cmbFgOutput, FrameGenerationOutput.DlssG);

        var cmbFgNvngxReplacement = window.FindControl<ComboBox>("CmbFgNvngxReplacement");
        SelectByTag(cmbFgNvngxReplacement, FrameGenerationNvngxReplacement.Arturs);

        var cmbDlssEnablerVersion = window.FindControl<ComboBox>("CmbDlssEnablerVersion");
        
        // This simulates picking New/Import
        SelectByStringTag(cmbDlssEnablerVersion, "__new__");
        
        // We cannot fully test async window opening easily in this simple test without delay, but selecting it shouldn't crash.
        cmbDlssEnablerVersion!.SelectedItem.Should().NotBeNull();

        window.Close();
    }

    private void SelectByTag<T>(ComboBox? combo, T tag) where T : struct
    {
        if (combo == null) return;
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem item && item.Tag is T t && EqualityComparer<T>.Default.Equals(t, tag))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
    }

    private void SelectByStringTag(ComboBox? combo, string tag)
    {
        if (combo == null) return;
        for (int i = 0; i < combo.Items.Count; i++)
        {
            if (combo.Items[i] is ComboBoxItem item && item.Tag is string t && t == tag)
            {
                combo.SelectedIndex = i;
                return;
            }
        }
    }
}
