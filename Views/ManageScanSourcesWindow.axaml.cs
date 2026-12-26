using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Views.Controls;

namespace OptiscalerClient.Views
{
    public partial class ManageScanSourcesWindow : DialogWindowBase, IGamepadInputHost
    {
        private readonly IPlatformCapabilities _platform = PlatformServiceFactory.CreatePlatformCapabilities();
        private readonly ComponentManagementService _componentService;
        private readonly ScanSourcesFormHelper _scanSourcesForm;
        private GamepadDialogNavigationHelper? _gamepadHelper;
        private WindowChromeBehavior? _chromeBehavior;

        GamepadHelperBase? IGamepadInputHost.GamepadHelper => _gamepadHelper;

        public ManageScanSourcesWindow()
        {
            InitializeComponent();
            InitializeDialogBehavior();
            _componentService = AppServices.Components;
            _scanSourcesForm = new ScanSourcesFormHelper(this, normalizeFolders: true, logContext: "ScanSources");
        }

        public ManageScanSourcesWindow(Window owner, ComponentManagementService componentService)
        {
            InitializeComponent();
            WindowScreenFitHelper.FitToScreen(this);
            _componentService = componentService;
            _scanSourcesForm = new ScanSourcesFormHelper(this, normalizeFolders: true, logContext: "ScanSources");

            this.Opacity = 0;

            // Title-bar dragging is provided by WindowChromeBehavior (auto-attached).

            this.Opened += (s, e) =>
            {
                this.Opacity = 1;
                var rootPanel = this.FindControl<Panel>("RootPanel");
                if (rootPanel != null)
                {
                    AnimationHelper.SetupPanelTransition(rootPanel);
                    rootPanel.Opacity = 1;
                }
                if (_gamepadHelper == null)
                {
                    _gamepadHelper = new GamepadDialogNavigationHelper(this, this.FindControl<ScrollViewer>("MainScrollViewer"));
                    _chromeBehavior ??= this.FindControl<WindowChrome>("Chrome")?.Behavior;
                    _chromeBehavior?.AttachGamepadBack(_gamepadHelper);
                }

                // Owner gamepad suspension is handled by DialogWindowBase.

                // Cap the window's height at "Default Sources" so it never grows to show
                // Filter Options/Custom Folders too - everything below scrolls instead.
                var defaultSourcesSection = this.FindControl<StackPanel>("DefaultSourcesSection");
                var mainScrollViewer = this.FindControl<ScrollViewer>("MainScrollViewer");
                if (defaultSourcesSection != null && mainScrollViewer != null && defaultSourcesSection.Bounds.Height > 0)
                {
                    mainScrollViewer.MaxHeight = defaultSourcesSection.Bounds.Height + 20; // +20 = StackPanel's top margin

                    // Force layout now (synchronously) so DesiredSize reflects the shrunk size
                    // before DialogCenterHelper re-centers - CenterOwner used the uncapped size.
                    this.UpdateLayout();
                }
            };

            // Registered after the Opened handler above so it runs once the height cap is applied.
            InitializeDialogBehavior(owner, dimOwner: true, centerOnOwner: true, suspendOwnerGamepad: true);

            this.Closed += (s, e) =>
            {
                _gamepadHelper?.Dispose();
                _gamepadHelper = null;
            };

            LoadCurrentSettings();
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private void LoadCurrentSettings()
        {
            var config = _componentService.Config.ScanSources;

            ScanSourcesFormHelper.ApplySourceToggles(this, config);

            ScanSourcesFormHelper.SetFilterMode(this, config.UpscalerFilter);

            var isWindows = _platform.IsWindows();
            var gridEpic = this.FindControl<Border>("GridEpic");
            var gridGOG = this.FindControl<Border>("GridGOG");
            var gridXbox = this.FindControl<Border>("GridXbox");
            var gridEA = this.FindControl<Border>("GridEA");
            var gridUbisoft = this.FindControl<Border>("GridUbisoft");
            var gridLutris = this.FindControl<Border>("GridLutris");
            if (gridEpic != null) gridEpic.IsVisible = isWindows;
            if (gridGOG != null) gridGOG.IsVisible = isWindows;
            if (gridXbox != null) gridXbox.IsVisible = isWindows;
            if (gridEA != null) gridEA.IsVisible = isWindows;
            if (gridUbisoft != null) gridUbisoft.IsVisible = isWindows;
            if (gridLutris != null) gridLutris.IsVisible = !isWindows; // Lutris is Linux-only

            _scanSourcesForm.LoadCustomFolders(config.CustomFolders);
        }

        private void BtnAddFolder_Click(object? sender, RoutedEventArgs e)
        {
            _scanSourcesForm.BtnAddFolder_Click(sender, e);
        }

        private void BtnRemoveFolder_Click(object? sender, RoutedEventArgs e)
        {
            _scanSourcesForm.BtnRemoveFolder_Click(sender, e);
        }

        private void BtnSave_Click(object? sender, RoutedEventArgs e)
        {
            ScanSourcesFormHelper.ReadSourceToggles(this, _componentService.Config.ScanSources);
            _componentService.Config.ScanSources.CustomFolders = _scanSourcesForm.CustomFolders.ToList();
            _componentService.Config.ScanSources.UpscalerFilter = ScanSourcesFormHelper.GetSelectedFilterMode(this);

            _componentService.SaveConfiguration();
            Close(true);
        }

        private void BtnCancel_Click(object? sender, RoutedEventArgs e)
        {
            Close(false);
        }
    }
}
