using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using OptiscalerClient.Helpers;
using OptiscalerClient.Services;

namespace OptiscalerClient.Views
{
    public partial class ManageScanSourcesWindow : DialogWindowBase, IGamepadInputHost
    {
        private readonly IPlatformCapabilities _platform = PlatformServiceFactory.CreatePlatformCapabilities();
        private readonly ComponentManagementService _componentService;
        private readonly ScanSourcesFormHelper _scanSourcesForm;

        GamepadHelperBase? IGamepadInputHost.GamepadHelper => DialogGamepadHelper;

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
            _componentService = componentService;
            _scanSourcesForm = new ScanSourcesFormHelper(this, normalizeFolders: true, logContext: "ScanSources");

            // Title-bar dragging is provided by WindowChromeBehavior (auto-attached).
            InitializeDialogPresentation(fitToScreen: true);

            // Registered after the Opened handler above so it runs once the height cap is applied.
            InitializeDialogBehavior(owner, dimOwner: true, centerOnOwner: true, suspendOwnerGamepad: true);

            LoadCurrentSettings();
        }

        protected override void OnDialogGamepadHelperCreated(GamepadDialogNavigationHelper helper)
        {
            base.OnDialogGamepadHelperCreated(helper);
            DialogChromeBehavior?.AttachGamepadBack(helper);
        }

        protected override void OnDialogOpened()
        {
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
