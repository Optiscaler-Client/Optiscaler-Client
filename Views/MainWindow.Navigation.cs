// Phase 3 presentation split: MainWindow shell member group.
using Avalonia.Controls;
using Avalonia.Interactivity;
using OptiscalerClient.Helpers;
using OptiscalerClient.Views.Presentation;


namespace OptiscalerClient.Views
{
    public partial class MainWindow
    {
        private static readonly string[] _viewNames = { "ViewGames", "ViewProfiles", "ViewProfileEditor", "ViewSettings", "ViewHelp" };

        /// <summary>Shell navigation seam; all tab switches go through this service.</summary>
        internal INavigationService Navigation { get; }

        private static AppView ViewFromName(string viewName) => viewName switch
        {
            "ViewProfiles" => AppView.Profiles,
            "ViewProfileEditor" => AppView.ProfileEditor,
            "ViewSettings" => AppView.Settings,
            "ViewHelp" => AppView.Help,
            _ => AppView.Games,
        };

        private static string ViewName(AppView view) => view switch
        {
            AppView.Profiles => "ViewProfiles",
            AppView.ProfileEditor => "ViewProfileEditor",
            AppView.Settings => "ViewSettings",
            AppView.Help => "ViewHelp",
            _ => "ViewGames",
        };

        private void SwitchToView(string viewName) => Navigation.Navigate(ViewFromName(viewName));

        /// <summary>Applies the active view to the five extracted UserControls.</summary>
        private void ApplyView(AppView view)
        {
            var viewName = ViewName(view);
            IsProfileEditorOpen = view == AppView.ProfileEditor;

            foreach (var name in _viewNames)
            {
                var grid = this.FindControl<Grid>(name);
                if (grid == null) continue;
                bool isActive = name == viewName;
                grid.Opacity = isActive ? 1.0 : 0.0;
                grid.IsHitTestVisible = isActive;
            }
        }

        private void NavGames_Click(object sender, RoutedEventArgs e)
        {
            SwitchToView("ViewGames");
        }

        private void NavProfiles_Click(object sender, RoutedEventArgs e)
        {
            SwitchToView("ViewProfiles");
            LoadProfilesView();
        }

        public void NavigateToProfiles()
        {
            var nav = this.FindControl<RadioButton>("NavProfiles");
            if (nav != null) nav.IsChecked = true;
            SwitchToView("ViewProfiles");
            LoadProfilesView();
        }

        private void NavHelp_Click(object sender, RoutedEventArgs e)
        {
            SwitchToView("ViewHelp");
            PopulateHelpContent();
        }

        /// <summary>Opens the Help view directly on the given help page (see assets/configs/help-pages.json).</summary>
        public void NavigateToHelp(string pageId)
        {
            _currentHelpPageId = pageId;
            var nav = this.FindControl<RadioButton>("NavHelp");
            if (nav != null) nav.IsChecked = true;
            SwitchToView("ViewHelp");
            PopulateHelpContent();
        }

        internal void BtnContextHelp_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is Control { Tag: string pageId })
                NavigateToHelp(pageId);
        }

        private async void BtnQuickTour_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    await new QuickTourWindow(this).ShowDialog(this);
                }
                catch (Exception ex) { DebugWindow.Log($"[MainWindow] Quick tour dialog failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnQuickTour_Click));
            }
        }

        private void NavSettings_Click(object sender, RoutedEventArgs e)
        {
            SwitchToView("ViewSettings");

            _isInitializingLanguage = true;
            try
            {
                var cmbLanguage = this.FindControl<ComboBox>("CmbLanguage");
                if (cmbLanguage != null)
                {
                    foreach (var baseItem in cmbLanguage.Items)
                    {
                        if (baseItem is ComboBoxItem item && item.Tag?.ToString() == App.CurrentLanguage)
                        {
                            cmbLanguage.SelectedItem = item;
                            break;
                        }
                    }
                }
                var tglAnimations = this.FindControl<ToggleSwitch>("TglAnimations");
                if (tglAnimations != null)
                {
                    tglAnimations.IsChecked = _componentService.Config.AnimationsEnabled;
                }
                var tglExperimentalFeatures = this.FindControl<ToggleSwitch>("TglExperimentalFeatures");
                if (tglExperimentalFeatures != null)
                {
                    tglExperimentalFeatures.IsChecked = _componentService.Config.ShowExperimentalFeatures;
                }
                var txtSteamGridApiKey = this.FindControl<TextBox>("TxtSteamGridApiKey");
                if (txtSteamGridApiKey != null)
                {
                    txtSteamGridApiKey.Text = _componentService.Config.SteamGridDBApiKey ?? string.Empty;
                }

                var cmbRenderingMode = this.FindControl<ComboBox>("CmbRenderingMode");
                if (cmbRenderingMode != null)
                {
                    var preference = _componentService.Config.RenderingModePreference ?? "hardware";
                    foreach (var baseItem in cmbRenderingMode.Items)
                    {
                        if (baseItem is ComboBoxItem item && item.Tag?.ToString() == preference)
                        {
                            cmbRenderingMode.SelectedItem = item;
                            break;
                        }
                    }
                }
                var txtRenderingModeAutoNotice = this.FindControl<TextBlock>("TxtRenderingModeAutoNotice");
                if (txtRenderingModeAutoNotice != null)
                {
                    txtRenderingModeAutoNotice.IsVisible = _componentService.Config.ForcedSoftwareRenderingActive;
                }

                PopulateDefaultGpuComboBox();
                RepopulateVersionCombos();
            }
            finally
            {
                _isInitializingLanguage = false;
            }
        }

        private void RepopulateVersionCombos()
        {
            // Version selectors are now managed via ManageDefaultVersionsWindow.
            // Nothing to repopulate in the config tab.
        }
    }
}
