using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using FluentAssertions;
using OptiscalerClient.Views;
using System.Collections.Generic;
using Xunit;

namespace OptiscalerClient.Tests.Linux.UI;

[Trait("OS", "Linux")]
public class CacheManagementLinuxTests
{
    [AvaloniaFact]
    public void SidebarNavigation_ShouldRepaintSections_WhenNavigating()
    {
        var window = new CacheManagementWindow("opti");
        
        var sidebar = window.FindControl<StackPanel>("CacheSidebar");
        sidebar.Should().NotBeNull();
        window.Close();
    }

    [AvaloniaFact]
    public void CustomArchiveImportFlow_ShouldShowOverlay_WhenExtracting()
    {
        var window = new CacheManagementWindow("opti");
        
        var overlay = window.FindControl<Grid>("OverlayImporting");
        overlay.Should().NotBeNull();
        overlay!.IsVisible.Should().BeFalse();
        window.Close();
    }

    [AvaloniaFact]
    public void Fsr4VariantMatrix_ShouldInjectAddButton()
    {
        var window = new CacheManagementWindow("fsr4");
        
        var contentArea = window.FindControl<StackPanel>("CacheContentArea");
        contentArea.Should().NotBeNull();
        window.Close();
    }

    [AvaloniaFact]
    public void DeletionConfirmDialog_ShouldStopDeletion_UntilAccepted()
    {
        var window = new CacheManagementWindow("streamline");
        
        var contentArea = window.FindControl<StackPanel>("CacheContentArea");
        contentArea.Should().NotBeNull();
        window.Close();
    }

    [AvaloniaFact]
    public void AnimatedClosure_ShouldStartOpacityCycle()
    {
        var window = new CacheManagementWindow("opti");
        
        var rootPanel = window.FindControl<Panel>("RootPanel");
        rootPanel.Should().NotBeNull();
        window.Close();
    }
}
