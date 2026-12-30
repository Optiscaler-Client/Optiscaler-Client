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

    [AvaloniaTheory]
    [InlineData("CmbFilterPlatform", nameof(GamePlatform.GOG), new[] { Plain })]
    [InlineData("CmbFilterTechnology", nameof(LibraryTechnology.Dlss), new[] { WithUpscaler })]
    [InlineData("CmbFilterVersion", "0.9.4", new[] { Installed })]
    public void ChoosingASelector_NarrowsTheList_AndResetRestoresIt(string comboName, string value, string[] expected)
    {
        WithWindow(window =>
        {
            window.RefreshAdvancedFilters();
            var combo = window.FindControl<ComboBox>(comboName)!;

            combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().Single(item => Equals(item.Tag, value));
            Dispatcher.UIThread.RunJobs();
            VisibleGames(window).Should().BeEquivalentTo(expected);

            // Reopening the flyout rebuilds the entries and must keep the choice.
            window.RefreshAdvancedFilters();
            ((ComboBoxItem)combo.SelectedItem!).Tag.Should().Be(value);

            window.BtnResetFilters_Click(null, new());
            Dispatcher.UIThread.RunJobs();
            VisibleGames(window).Should().BeEquivalentTo(WithUpscaler, Installed, Favorite, Plain);
            combo.SelectedIndex.Should().Be(0);
        });
    }

    [AvaloniaFact]
    public void Sorting_ReordersTheList_ButOrganizeModeAndTheSavedOrderStayCustom()
    {
        string[] custom = [WithUpscaler, Installed, Favorite, Plain];
        WithWindow(window =>
        {
            void Choose(LibrarySortMode? mode)
            {
                window.RefreshAdvancedFilters();
                var combo = window.FindControl<ComboBox>("CmbSort")!;
                combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().Single(item => Equals(item.Tag, mode?.ToString()));
                Dispatcher.UIThread.RunJobs();
            }

            Choose(LibrarySortMode.NameDescending);
            VisibleGames(window).Should().Equal(WithUpscaler, Plain, Installed, Favorite);
            Choose(LibrarySortMode.Platform);
            VisibleGames(window).Should().Equal(Favorite, Installed, WithUpscaler, Plain);
            Choose(LibrarySortMode.NameAscending);
            VisibleGames(window).Should().Equal(Favorite, Installed, Plain, WithUpscaler);

            window.BtnEditMode_Click(null, new());
            VisibleGames(window).Should().Equal(custom);
            window.BtnEditModeDone_Click(null, new());
            VisibleGames(window).Should().Equal(Favorite, Installed, Plain, WithUpscaler);

            // Clearing the filters is not meant to touch the order.
            window.BtnResetFilters_Click(null, new());
            VisibleGames(window).Should().Equal(Favorite, Installed, Plain, WithUpscaler);

            Choose(null);
            VisibleGames(window).Should().Equal(custom);
        });
    }

    [Fact]
    public void SelectorFilters_SurviveSavingUiState()
    {
        using var folder = new TempDirectoryFixture("ui-filters");
        var store = new UiStateStore(Path.Combine(folder.Root, "ui-state.json"));
        var filters = new LibraryFilters
        {
            Platform = GamePlatform.Steam,
            Technology = LibraryTechnology.Xess,
            Compatibility = CompatibilityStatus.Unconfirmed,
            InstalledVersion = "0.9.4"
        };

        store.Save(new UiState { AdvancedFilters = filters, SortMode = LibrarySortMode.Platform });

        store.Load()!.SortMode.Should().Be(LibrarySortMode.Platform);
        store.Load()!.AdvancedFilters.Should().BeEquivalentTo(filters);
    }

    [Fact]
    public void SelectorFilters_Combine_AndUnknownGamesCountAsUnconfirmed()
    {
        var match = new Game { Name = "match", Platform = GamePlatform.Steam, FsrVersion = "3.1" };
        var games = new[]
        {
            match,
            new Game { Name = "listed", Platform = GamePlatform.Steam, FsrVersion = "3.1" },
            new Game { Name = "other platform", Platform = GamePlatform.Epic, FsrVersion = "3.1" },
            new Game { Name = "other technology", Platform = GamePlatform.Steam, DlssVersion = "3.7" },
        };
        var filters = new LibraryFilters
        {
            Platform = GamePlatform.Steam,
            Technology = LibraryTechnology.Fsr,
            Compatibility = CompatibilityStatus.Unconfirmed
        };

        GameLibraryFilterService.Apply(games, filters,
                game => game.Name == "listed" ? CompatibilityStatus.Compatible : null)
            .Should().Equal(match);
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
                new Game { Name = Installed, IsOptiscalerInstalled = true, OptiscalerVersion = "0.9.4" },
                new Game { Name = Favorite, IsFavorite = true },
                new Game { Name = Plain, Platform = GamePlatform.GOG },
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
        config.UiState.AdvancedFilters = new();
        config.UiState.SortMode = LibrarySortMode.Custom;
    }

    // Reached through the button like a user would, not through the window's name lookup.
    private static CheckBox FilterCheckBox(MainWindow window, string name)
    {
        var flyout = (Flyout)window.FindControl<Button>("BtnFilters")!.Flyout!;
        return ((StackPanel)flyout.Content!).Children.OfType<Border>()
            .Select(border => border.Child).OfType<CheckBox>()
            .Single(checkBox => checkBox.Name == name);
    }

    private static IEnumerable<string> VisibleGames(MainWindow window) =>
        window.FindControl<ListBox>("LstGames")!.Items.OfType<Game>().Select(game => game.Name);
}
