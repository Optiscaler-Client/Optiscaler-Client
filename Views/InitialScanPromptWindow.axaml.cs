using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.VisualTree;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using OptiscalerClient.Services;

namespace OptiscalerClient.Views
{
    public sealed class InitialScanOptions
    {
        public ScanSourcesConfig ScanSources { get; }
        public List<string> DriveRoots { get; }
        public bool RefreshCoversOnly { get; }
        public UpscalerFilterMode UpscalerFilter { get; }

        public InitialScanOptions(ScanSourcesConfig scanSources, List<string> driveRoots, bool refreshCoversOnly = false, UpscalerFilterMode upscalerFilter = UpscalerFilterMode.ShowAll)
        {
            ScanSources = scanSources;
            DriveRoots = driveRoots;
            RefreshCoversOnly = refreshCoversOnly;
            UpscalerFilter = upscalerFilter;
        }
    }

    public partial class InitialScanPromptWindow : DialogWindowBase, IGamepadInputHost
    {
        private readonly IPlatformCapabilities _platform = PlatformServiceFactory.CreatePlatformCapabilities();
        private readonly ComponentManagementService _componentService;
        private readonly List<DriveToggle> _driveToggles = new();
        private readonly ScanSourcesFormHelper _scanSourcesForm;
        private GamepadDialogNavigationHelper? _gamepadHelper;

        GamepadHelperBase? IGamepadInputHost.GamepadHelper => _gamepadHelper;

        public InitialScanPromptWindow()
        {
            InitializeComponent();
            InitializeDialogBehavior();
            _componentService = AppServices.Components;
            _scanSourcesForm = new ScanSourcesFormHelper(this, normalizeFolders: false, logContext: "ScanPrompt");
        }

        public InitialScanPromptWindow(Window owner, ComponentManagementService componentService, bool isFirstTime = true)
        {
            InitializeComponent();
            InitializeDialogBehavior(owner);
            WindowScreenFitHelper.FitToScreen(this);
            _componentService = componentService;
            _scanSourcesForm = new ScanSourcesFormHelper(this, normalizeFolders: false, logContext: "ScanPrompt");

            this.Opacity = 0;

            var titleBar = this.FindControl<Border>("TitleBar");
            if (titleBar != null)
            {
                titleBar.PointerPressed += (s, e) => this.BeginMoveDrag(e);
            }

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
                }

                // Cap the window's height so it covers everything from the top of this dialog's
                // content (Refresh covers only + Filter Options) through the bottom of "Drives to
                // Scan" - Sources/Custom Folders below that scroll instead of growing the window.
                var contentRoot = this.FindControl<StackPanel>("MainScrollContent");
                var drivesSection = this.FindControl<StackPanel>("DrivesToScanSection");
                var mainScrollViewer = this.FindControl<ScrollViewer>("MainScrollViewer");
                var drivesBottom = (contentRoot != null && drivesSection != null && drivesSection.Bounds.Height > 0)
                    ? drivesSection.TranslatePoint(new Point(0, drivesSection.Bounds.Height), contentRoot)
                    : null;
                if (mainScrollViewer != null && drivesBottom.HasValue)
                {
                    mainScrollViewer.MaxHeight = drivesBottom.Value.Y + 20; // +20 = content StackPanel's top margin

                    // Force layout now (synchronously) so DesiredSize reflects the shrunk size
                    // before DialogCenterHelper re-centers - CenterOwner used the uncapped size.
                    this.UpdateLayout();
                }
            };

            // Registered after the Opened handler above so it runs once the height cap is applied.
            DialogCenterHelper.Register(this, owner);

            this.Closed += (s, e) =>
            {
                _gamepadHelper?.Dispose();
                _gamepadHelper = null;
            };

            ApplyTitleText(isFirstTime);
            LoadCurrentSettings();
            PopulateDrives();
            LoadCustomFolders();
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private void LoadCurrentSettings()
        {
            var config = _componentService.Config.ScanSources;

            ScanSourcesFormHelper.ApplySourceToggles(this, config);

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

            ScanSourcesFormHelper.SetFilterMode(this, _componentService.Config.ScanSources.UpscalerFilter);
        }

        private void LoadCustomFolders()
        {
            _scanSourcesForm.LoadCustomFolders(_componentService.Config.ScanSources.CustomFolders);
        }

        private void BtnAddFolder_Click(object? sender, RoutedEventArgs e)
        {
            _scanSourcesForm.BtnAddFolder_Click(sender, e);
        }

        private void BtnRemoveFolder_Click(object? sender, RoutedEventArgs e)
        {
            _scanSourcesForm.BtnRemoveFolder_Click(sender, e);
        }

        private void ApplyTitleText(bool isFirstTime)
        {
            var title = this.FindControl<TextBlock>("TxtTitle");
            var desc = this.FindControl<TextBlock>("TxtDesc");

            var titleKey = isFirstTime ? "TxtInitialScanTitle" : "TxtScanSetupTitle";
            var descKey = isFirstTime ? "TxtInitialScanDesc" : "TxtScanSetupDesc";

            title?.SetValue(TextBlock.TextProperty, GetResourceText(titleKey, title?.Text ?? ""));
            desc?.SetValue(TextBlock.TextProperty, GetResourceText(descKey, desc?.Text ?? ""));
        }

        private static string GetResourceText(string key, string fallback)
        {
            return Application.Current?.FindResource(key) as string ?? fallback;
        }

        private void PopulateDrives()
        {
            var pnlDriveList = this.FindControl<StackPanel>("PnlDriveList");
            var txtNoDrives = this.FindControl<TextBlock>("TxtNoDrives");
            if (pnlDriveList == null) return;

            pnlDriveList.Children.Clear();
            _driveToggles.Clear();

            var drivePaths = _platform.IsLinux()
                ? GetLinuxDrives()
                : DriveInfo.GetDrives()
                    .Where(d => d.IsReady && (d.DriveType == DriveType.Fixed ||
                                              d.DriveType == DriveType.Removable ||
                                              d.DriveType == DriveType.Network))
                    .Select(d => d.Name)
                    .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                    .ToList();

            if (drivePaths.Count == 0)
            {
                if (txtNoDrives != null)
                    txtNoDrives.IsVisible = true;
                return;
            }

            if (txtNoDrives != null)
                txtNoDrives.IsVisible = false;

            foreach (var drivePath in drivePaths)
            {
                var toggle = new ToggleSwitch
                {
                    IsChecked = true,
                    OnContent = "",
                    OffContent = "",
                    Focusable = false
                };

                var row = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,Auto")
                };

                var text = new TextBlock
                {
                    Text = drivePath,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    Foreground = Application.Current?.FindResource("BrTextPrimary") as IBrush ?? Brushes.White
                };

                row.Children.Add(text);
                Grid.SetColumn(text, 0);

                row.Children.Add(toggle);
                Grid.SetColumn(toggle, 1);

                var border = new Border
                {
                    Classes = { "InteractiveOption" },
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(8, 4),
                    Margin = new Thickness(-8, 0),
                    Child = row
                };

                pnlDriveList.Children.Add(border);
                _driveToggles.Add(new DriveToggle(drivePath, toggle));
            }
        }

        /// <summary>
        /// Returns a deduplicated 3-bucket list of relevant mount points on Linux:
        /// root (/), the user's home partition (if on a separate mount), and
        /// removable/external drives under /run/media, /media, or /mnt.
        /// </summary>
        private static List<string> GetLinuxDrives()
        {
            var result = new List<string>();

            // Bucket 1: root is always present
            result.Add("/");

            // Bucket 2: home partition (only if separate from /)
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (!string.IsNullOrEmpty(home))
            {
                var realHome = System.IO.Path.GetFullPath(home);
                var homeMount = FindMountPoint(realHome);
                if (!string.IsNullOrEmpty(homeMount) && homeMount != "/")
                    result.Add(homeMount);
            }

            // Bucket 3: external / removable drives
            var externalPrefixes = new[] { "/run/media", "/media", "/mnt" };
            try
            {
                foreach (var line in File.ReadAllLines("/proc/mounts"))
                {
                    var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length < 2) continue;
                    var mp = UnescapeMountPoint(parts[1]);
                    if (externalPrefixes.Any(p => mp.StartsWith(p, StringComparison.Ordinal)))
                    {
                        if (!result.Contains(mp))
                            result.Add(mp);
                    }
                }
            }
            catch { /* /proc/mounts unavailable — skip externals */ }

            return result;
        }

        private static string FindMountPoint(string path)
        {
            try
            {
                var current = path;
                while (!string.IsNullOrEmpty(current))
                {
                    if (DriveInfo.GetDrives().Any(d => d.Name == current + "/" || d.Name == current))
                        return current;
                    var parent = System.IO.Path.GetDirectoryName(current);
                    if (parent == current) break;
                    current = parent ?? string.Empty;
                }
            }
            catch { /* ignore */ }
            return "/";
        }

        private static string UnescapeMountPoint(string raw) =>
            raw.Replace("\\040", " ").Replace("\\011", "\t").Replace("\\012", "\n").Replace("\\134", "\\");

        private void BorderRefreshCovers_PointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.Source is ToggleSwitch || (e.Source as Visual)?.FindAncestorOfType<ToggleSwitch>() != null)
                return;

            var tgl = this.FindControl<ToggleSwitch>("TglRefreshCoversOnly");
            if (tgl != null)
            {
                tgl.IsChecked = !(tgl.IsChecked ?? false);
            }
        }

        private void TglRefreshCoversOnly_IsCheckedChanged(object? sender, RoutedEventArgs e)
        {
            var isCoversOnly = (sender as ToggleSwitch)?.IsChecked ?? false;
            var pnl = this.FindControl<StackPanel>("PnlScanOptions");
            if (pnl != null)
                pnl.IsEnabled = !isCoversOnly;
            var pnlFilter = this.FindControl<StackPanel>("PnlUpscalerFilter");
            if (pnlFilter != null)
                pnlFilter.IsEnabled = !isCoversOnly;

            var btnStartScan = this.FindControl<Button>("BtnStartScan");
            if (btnStartScan != null)
            {
                var resourceKey = isCoversOnly ? "TxtRefreshCoversTitle" : "TxtInitialScanStart";
                if (this.TryFindResource(resourceKey, out var val) && val is string text)
                {
                    btnStartScan.Content = text;
                }
            }
        }

        private void BtnStartScan_Click(object? sender, RoutedEventArgs e)
        {
            var sources = new ScanSourcesConfig();
            ScanSourcesFormHelper.ReadSourceToggles(this, sources);
            sources.CustomFolders = _scanSourcesForm.CustomFolders.ToList();

            // Sync custom folders back to config so ManageScanSourcesWindow sees them
            _componentService.Config.ScanSources.CustomFolders = _scanSourcesForm.CustomFolders.ToList();
            _componentService.SaveConfiguration();

            var selectedDrives = _driveToggles
                .Where(d => d.Toggle.IsChecked ?? false)
                .Select(d => d.Root)
                .ToList();

            var refreshCoversOnly = this.FindControl<ToggleSwitch>("TglRefreshCoversOnly")?.IsChecked ?? false;
            var filterMode = ScanSourcesFormHelper.GetSelectedFilterMode(this);

            Close(new InitialScanOptions(sources, selectedDrives, refreshCoversOnly, filterMode));
        }

        private void BtnClose_Click(object? sender, RoutedEventArgs e)
        {
            Close(null);
        }

        private sealed class DriveToggle
        {
            public string Root { get; }
            public ToggleSwitch Toggle { get; }

            public DriveToggle(string root, ToggleSwitch toggle)
            {
                Root = root;
                Toggle = toggle;
            }
        }
    }
}
