using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Tests.Common;
using OptiscalerClient.Views;
using Xunit;

namespace OptiscalerClient.Tests.Shared.UI;

[Trait("OS", "Shared")]
public class GameFiltersTests
{
    private const string WithUpscaler = "With upscaler";
    private const string Installed = "Installed";
    private const string Favorite = "Favorite";
    private const string Plain = "Plain";

    /// <summary>
    /// The filter checkboxes live in a flyout, whose content is outside the window's logical tree
    /// until it opens. When the shell could not find them, every click reset all three filters.
    /// </summary>
    [AvaloniaTheory]
    [InlineData("ChkHideNoUpscaler", new[] { WithUpscaler, Installed })]
    [InlineData("ChkOnlyInstalled", new[] { Installed })]
    [InlineData("ChkOnlyFavorites", new[] { Favorite })]
    public void CheckingAFilter_NarrowsTheList_AndUncheckingRestoresIt(string checkBoxName, string[] expected)
    {
        WithWindow(window =>
        {
            var checkBox = FilterCheckBox(window, checkBoxName);

            checkBox.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            VisibleGames(window).Should().BeEquivalentTo(expected);

            checkBox.IsChecked = false;
            Dispatcher.UIThread.RunJobs();
            VisibleGames(window).Should().BeEquivalentTo(WithUpscaler, Installed, Favorite, Plain);
        });
    }

    [AvaloniaFact]
    public void SavedFilters_AreAllRestoredOnStartup()
    {
        SetSavedFilters(true);

        WithWindow(window =>
        {
            FilterCheckBox(window, "ChkHideNoUpscaler").IsChecked.Should().BeTrue();
            FilterCheckBox(window, "ChkOnlyInstalled").IsChecked.Should().BeTrue();
            FilterCheckBox(window, "ChkOnlyFavorites").IsChecked.Should().BeTrue();

            var config = AppServices.Components.Config;
            config.HideGamesWithoutUpscaler.Should().BeTrue();
            config.ShowOnlyInstalled.Should().BeTrue();
            config.ShowOnlyFavorites.Should().BeTrue();
        });
    }

    private static void WithWindow(Action<MainWindow> test)
    {
        var window = new MainWindow(new FakeGpuDetectionService());
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();

            var games = (List<Game>)typeof(MainWindow)
                .GetField("_allGames", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;
            games.Clear();
            games.AddRange(
            [
                new Game { Name = WithUpscaler, DlssVersion = "3.7.0" },
                new Game { Name = Installed, IsOptiscalerInstalled = true },
                new Game { Name = Favorite, IsFavorite = true },
                new Game { Name = Plain },
            ]);

            test(window);
        }
        finally
        {
            window.Close();
            SetSavedFilters(false);
        }
    }

    private static void SetSavedFilters(bool value)
    {
        var config = AppServices.Components.Config;
        config.HideGamesWithoutUpscaler = value;
        config.ShowOnlyInstalled = value;
        config.ShowOnlyFavorites = value;
    }

    // Reached through the button like a user would, not through the window's name lookup.
    private static CheckBox FilterCheckBox(MainWindow window, string name)
    {
        var flyout = (Flyout)window.FindControl<Button>("BtnFilters")!.Flyout!;
        return ((StackPanel)flyout.Content!).Children.OfType<Border>()
            .Select(border => (CheckBox)border.Child!)
            .Single(checkBox => checkBox.Name == name);
    }

    private static IEnumerable<string> VisibleGames(MainWindow window) =>
        window.FindControl<ListBox>("LstGames")!.Items.OfType<Game>().Select(game => game.Name);
}
