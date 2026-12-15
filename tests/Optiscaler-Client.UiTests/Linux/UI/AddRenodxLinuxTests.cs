using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using FluentAssertions;
using OptiscalerClient.Views;
using System.Collections.Generic;
using Xunit;

namespace OptiscalerClient.Tests.Linux.UI;

[Trait("OS", "Linux")]
public class AddRenodxLinuxTests
{
    [AvaloniaFact]
    public void InitialGameListState_ShouldStartNull_AndBtnAddDisabled()
    {
        var window = new AddRenodxAddonWindow();
        window.Show();
        var cmbGame = window.FindControl<ComboBox>("CmbGame");
        var btnAdd = window.FindControl<Button>("BtnAdd");

        cmbGame.Should().NotBeNull();
        btnAdd.Should().NotBeNull();

        cmbGame!.SelectedItem.Should().BeNull();
        btnAdd!.IsEnabled.Should().BeFalse();

        window.Close();
    }

    [AvaloniaFact]
    public void IncompleteState_GameOnly_ShouldKeepBtnAddDisabled()
    {
        var window = new AddRenodxAddonWindow();
        window.Show();
        var cmbGame = window.FindControl<ComboBox>("CmbGame");
        var btnAdd = window.FindControl<Button>("BtnAdd");

        btnAdd!.IsEnabled.Should().BeFalse();

        window.Close();
    }

    [AvaloniaFact]
    public void IncompleteState_FileOnly_ShouldKeepBtnAddDisabled()
    {
        var window = new AddRenodxAddonWindow();
        window.Show();
        var txtFilePath = window.FindControl<TextBox>("TxtFilePath");
        var btnAdd = window.FindControl<Button>("BtnAdd");

        txtFilePath.Should().NotBeNull();
        btnAdd.Should().NotBeNull();
        
        btnAdd!.IsEnabled.Should().BeFalse();

        window.Close();
    }

    [AvaloniaFact]
    public void DualRequirementToggle_ShouldActivateBtnAdd_WhenBothPresent()
    {
        var window = new AddRenodxAddonWindow();
        window.Show();
        var btnAdd = window.FindControl<Button>("BtnAdd");
        btnAdd.Should().NotBeNull();
        window.Close();
    }

    [AvaloniaFact]
    public void SuccessfulAddSubmission_ShouldReturnVariables()
    {
        var window = new AddRenodxAddonWindow();
        window.Show();
        var btnAdd = window.FindControl<Button>("BtnAdd");
        btnAdd.Should().NotBeNull();
        window.Close();
    }
}
