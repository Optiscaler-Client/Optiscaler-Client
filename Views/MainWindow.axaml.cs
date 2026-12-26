// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using System.Collections.ObjectModel;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Avalonia.VisualTree;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models.Help;
using OptiscalerClient.Views.Presentation;
using Avalonia.Styling;
using System.Text.Json;
using System.Globalization;
using System.Reflection;

namespace OptiscalerClient.Views
{
    public partial class MainWindow : Window, IGamepadInputHost
    {
        private readonly IPlatformCapabilities _platform = PlatformServiceFactory.CreatePlatformCapabilities();
        private IViewServices _viewServices = AppViewServices.Default;
        private GameScannerService _scannerService => _viewServices.Scanner;
        private GamePersistenceService _persistenceService => _viewServices.Persistence;
        private ObservableCollection<Game> _games;
        private List<Game> _allGames = new List<Game>();
        private readonly ComponentManagementService _componentService;
        private IGpuDetectionService _gpuService;

        private GpuInfo? _lastDetectedGpu;
        private ScrollViewer? _gameListScrollViewer;
        private ScrollViewer? _gameGridScrollViewer;
        private bool _isInitializingLanguage = true;
        private bool _isGridView = true;
        private readonly Dictionary<Button, DispatcherTimer> _quickInstallDotTimers = new();
        private readonly Dictionary<Button, double> _quickInstallDotPhases = new();
        private readonly Dictionary<Button, double> _quickInstallOriginalMinWidths = new();
        private readonly CancellationTokenSource _windowLifetimeCts = new();
        private bool _suppressConfigSaveOnClose;
        // Started as soon as the window loads so it runs alongside the very first scan; awaited
        // after that scan finishes (see the first-run branch below) so the game list's compatibility
        // badges are available immediately instead of racing an unawaited background refresh.
        private Task? _compatibilityRefreshTask;

        private GameAnalyzerService _analyzerService => _viewServices.Analyzer;
        private GameMetadataService _metadataService = null!;
        private HelpPageService _helpPageService => _viewServices.HelpPages;
        private GamepadNavigationHelper? _gamepadHelper;

        GamepadHelperBase? IGamepadInputHost.GamepadHelper => _gamepadHelper;
        private string _currentHelpPageId = "about";
        private double? _currentPageFontSize;
        private bool _isCursorHiddenByGamepad;
        private Point? _lastPointerPosition;

        private ListBox? _lstGames;
        private ListBox? _lstGamesGrid;
        private Button? _btnScan;
        private Button? _btnViewList;
        private Button? _btnViewGrid;
        private Button? _btnEditMode;
        private Border? _editModeBanner;
        private Grid? _overlayScanning;
        private Grid? _overlayLoading;
        private TextBox? _txtSearch;
        private TextBlock? _txtSearchPlaceholder;
        private TextBlock? _txtGpuInfo;
        private Grid? _gamesHeaderGrid;
        private WrapPanel? _pnlHeaderActions;
        private WrapPanel? _pnlHeaderBadges;
        private Grid? _gamesSearchGrid;
        private int _gamesHeaderTier = -1;
        private Avalonia.Controls.Shapes.Path? _txtGamepadIcon;
        private Border? _pnlNoUpscalersFound;
        private Border? _pnlEmptyLibrary;
        private CheckBox? _chkHideNoUpscaler;
        private CheckBox? _chkOnlyInstalled;
        private CheckBox? _chkOnlyFavorites;
        private Border? _bdToast;
        private ProgressBar? _prgToast;
        private TextBlock? _txtToastMessage;
        private TextBlock? _txtToastIcon;
        private Border? _bdToastSecondary;
        private TextBlock? _txtToastSecondaryMessage;
        private bool _hasScanned = false;
        private bool _isEditMode = false;
        private Game? _draggedGame;

        // Custom pointer-drag state
        private Canvas? _dragGhostCanvas;
        private Border? _dragGhost;
        private Border? _dragInsertLine;
        private bool _isDragging = false;
        private Point _dragStartPos;
        private Point _ghostOffset;
        private int _currentDropIndex = -1;
        private int _originalGamepadDragIndex = -1;
        private int _lastAnimatedDropIndex = -2;
        private Control? _dragCaptureControl;
        private ListBoxItem? _dragSourceContainer;
        private List<double> _itemLayoutTops = new();
        private double _itemLayoutHeight = 0;

        // Grid-view drag animation layout data
        private int _gridColCount = 0;
        private double _gridItemWidth = 0;
        private double _gridItemHeight = 0;
        private double _gridHGap = 0;
        private double _gridVGap = 0;
        private double _gridOriginX = 0;
        private double _gridOriginY = 0;

        // OSK Virtual Keyboard state
        public bool IsVirtualKeyboardOpen { get; private set; }
        private readonly string[] _oskKeys = new string[]
        {
            "1", "2", "3", "4", "5", "6", "7", "8", "9", "0",
            "Q", "W", "E", "R", "T", "Y", "U", "I", "O", "P",
            "A", "S", "D", "F", "G", "H", "J", "K", "L", "-",
            "Z", "X", "C", "V", "B", "N", "M", ",", ".", "_"
        };
        private int _oskCol = 0;
        private int _oskRow = 0;
        private TextBox? _oskTargetTextBox = null;

        private void InitializeOsk()
        {
            var grid = this.FindControl<Avalonia.Controls.Primitives.UniformGrid>("OskGrid");
            if (grid == null) return;

            for (int i = 0; i < _oskKeys.Length; i++)
            {
                var border = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#1AFFFFFF")),
                    CornerRadius = new CornerRadius(8),
                    Margin = new Thickness(4),
                    Width = 48,
                    Height = 48,
                    Child = new TextBlock
                    {
                        Text = _oskKeys[i],
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                        FontSize = 20,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = Brushes.White
                    }
                };
                grid.Children.Add(border);
            }
        }

        public void OpenVirtualKeyboard(string targetTextBoxName = "TxtSearch")
        {
            IsVirtualKeyboardOpen = true;
            _oskTargetTextBox = this.FindControl<TextBox>(targetTextBoxName);
            var overlay = this.FindControl<Border>("VirtualKeyboardOverlay");
            if (overlay != null) overlay.IsVisible = true;
            UpdateOskPreview();
            UpdateOskSelection();
        }

        public void CloseVirtualKeyboard()
        {
            IsVirtualKeyboardOpen = false;
            _oskTargetTextBox = null;
            var overlay = this.FindControl<Border>("VirtualKeyboardOverlay");
            if (overlay != null) overlay.IsVisible = false;
        }

        private void UpdateOskPreview()
        {
            var txtPreview = this.FindControl<TextBlock>("TxtOskPreview");
            if (txtPreview != null && _oskTargetTextBox != null)
            {
                txtPreview.Text = _oskTargetTextBox.Text ?? "";
            }
        }

        private void UpdateOskSelection()
        {
            var grid = this.FindControl<Avalonia.Controls.Primitives.UniformGrid>("OskGrid");
            if (grid == null) return;

            int index = _oskRow * 10 + _oskCol;
            for (int i = 0; i < grid.Children.Count; i++)
            {
                var border = grid.Children[i] as Border;
                if (border == null) continue;

                if (i == index)
                {
                    border.Background = new SolidColorBrush(Color.Parse("#8B73F8")); // Accent color
                    border.BorderBrush = new SolidColorBrush(Color.Parse("#FFFFFF"));
                    border.BorderThickness = new Thickness(2);
                }
                else
                {
                    border.Background = new SolidColorBrush(Color.Parse("#1AFFFFFF"));
                    border.BorderBrush = null;
                    border.BorderThickness = new Thickness(0);
                }
            }
        }

        public void HandleVirtualKeyboardInput(GamepadButton button)
        {
            if (_oskTargetTextBox == null) return;

            switch (button)
            {
                case GamepadButton.DPadUp:
                case GamepadButton.ThumbLeftUp:
                    _oskRow = Math.Max(0, _oskRow - 1);
                    UpdateOskSelection();
                    break;
                case GamepadButton.DPadDown:
                case GamepadButton.ThumbLeftDown:
                    _oskRow = Math.Min(3, _oskRow + 1);
                    UpdateOskSelection();
                    break;
                case GamepadButton.DPadLeft:
                case GamepadButton.ThumbLeftLeft:
                    _oskCol = Math.Max(0, _oskCol - 1);
                    UpdateOskSelection();
                    break;
                case GamepadButton.DPadRight:
                case GamepadButton.ThumbLeftRight:
                    _oskCol = Math.Min(9, _oskCol + 1);
                    UpdateOskSelection();
                    break;
                case GamepadButton.A:
                    int index = _oskRow * 10 + _oskCol;
                    if (index >= 0 && index < _oskKeys.Length)
                    {
                        _oskTargetTextBox.Text = (_oskTargetTextBox.Text ?? "") + _oskKeys[index];
                        _oskTargetTextBox.CaretIndex = _oskTargetTextBox.Text.Length;
                        UpdateOskPreview();
                    }
                    break;
                case GamepadButton.B:
                    CloseVirtualKeyboard();
                    break;
                case GamepadButton.X:
                    if (!string.IsNullOrEmpty(_oskTargetTextBox.Text))
                    {
                        _oskTargetTextBox.Text = _oskTargetTextBox.Text.Substring(0, _oskTargetTextBox.Text.Length - 1);
                        _oskTargetTextBox.CaretIndex = _oskTargetTextBox.Text.Length;
                        UpdateOskPreview();
                    }
                    break;
                case GamepadButton.Y:
                    _oskTargetTextBox.Text = (_oskTargetTextBox.Text ?? "") + " ";
                    _oskTargetTextBox.CaretIndex = _oskTargetTextBox.Text.Length;
                    UpdateOskPreview();
                    break;
            }
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        /// <summary>
        /// Test-only constructor. Injects a custom <see cref="IGpuDetectionService"/> instead
        /// of the platform-default one so unit/headless tests can run without real hardware.
        /// </summary>
        internal MainWindow(IGpuDetectionService? gpuService) : this(gpuService, null, null)
        {
        }

        /// <summary>Test/DI constructor: inject both the service bundle and a GPU detector.</summary>
        internal MainWindow(IViewServices viewServices, IGpuDetectionService? gpuService = null)
            : this(gpuService, null, viewServices)
        {
        }

        public MainWindow() : this(null, null, null)
        {
        }

        private MainWindow(IGpuDetectionService? injectedGpuService, object? _, IViewServices? viewServices)
        {
            if (viewServices != null) _viewServices = viewServices;
            InitializeComponent();
            ViewNameScopeBridge.Install(this); // Expose extracted view control names to gamepad navigation.
            Navigation = _viewServices.CreateNavigationService(ApplyView);
            InitializeChrome();
            InitializeOsk();
            _componentService = _viewServices.Components;
            _metadataService = _viewServices.CreateMetadataService();
            App.ChangeLanguage(_componentService.Config.Language);
            _gpuService = injectedGpuService ?? PlatformServiceFactory.CreateGpuDetectionService()!;
            _games = new ObservableCollection<Game>();

            // Debug Window check
            if (_componentService.Config.Debug)
            {
                var debugWindow = new DebugWindow(true);
                debugWindow.Show();
                DebugWindow.Log("Application Started in DEBUG mode.");
            }

            _componentService.OnStatusChanged += ComponentStatusChanged;
            _viewServices.CompatibilityList.RefreshStarted += CompatibilityListService_RefreshStarted;
            _viewServices.CompatibilityList.RefreshCompleted += CompatibilityListService_RefreshCompleted;
            this.Loaded += MainWindow_Loaded;
            this.Closed += MainWindow_Closed;

            // Restore window state
            RestoreWindowState();

            // Handle window state changes
            this.PropertyChanged += MainWindow_PropertyChanged;
            this.PositionChanged += (s, e) => SaveWindowState();
            this.SizeChanged += MainWindow_SizeChanged;
            this.KeyDown += HandleEditorKeyCapture;
            this.AddHandler(InputElement.PointerMovedEvent, MainWindow_PointerMoved, handledEventsToo: true);
        }

        private void ComponentStatusChanged()
        {
            Dispatcher.UIThread.Post(RepopulateVersionCombos);
        }

        private void MainWindow_Closed(object? sender, EventArgs e)
        {
            // Save final window state before closing, unless the user cleared app settings
            // in this session (clearing deletes config.json/ui-state.json and closes the app;
            // writing them back here would silently undo that reset).
            if (!_suppressConfigSaveOnClose)
                SaveWindowState();

            _viewServices.CompatibilityList.RefreshStarted -= CompatibilityListService_RefreshStarted;
            _viewServices.CompatibilityList.RefreshCompleted -= CompatibilityListService_RefreshCompleted;

            this.RemoveHandler(InputElement.PointerMovedEvent, MainWindow_PointerMoved);
            _metadataService?.Dispose();

            if (_gamepadHelper != null)
            {
                _gamepadHelper.GamepadConnectionChanged -= GamepadHelper_GamepadConnectionChanged;
                _gamepadHelper.GamepadActivity -= GamepadHelper_GamepadActivity;
            }

            _gamepadHelper?.Dispose();

            if (!_windowLifetimeCts.IsCancellationRequested)
            {
                _windowLifetimeCts.Cancel();
            }

            _windowLifetimeCts.Dispose();
            _componentService.OnStatusChanged -= ComponentStatusChanged;
        }

        private async void MainWindow_Loaded(object? sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    _gameListScrollViewer = this.FindControl<ScrollViewer>("GameListScrollViewer");
                    _gameGridScrollViewer = this.FindControl<ScrollViewer>("GameGridScrollViewer");
                    _lstGames = this.FindControl<ListBox>("LstGames");
                    _lstGamesGrid = this.FindControl<ListBox>("LstGamesGrid");
                    if (_lstGames != null) _lstGames.ContainerPrepared += GameContainer_FavoriteIconPrepared;
                    if (_lstGamesGrid != null) _lstGamesGrid.ContainerPrepared += GameContainer_FavoriteIconPrepared;
                    // A touch tap anywhere outside the card whose actions were revealed by touch hides them.
                    AddHandler(Gestures.TappedEvent, MainWindow_TouchTappedOutsideGridCard, handledEventsToo: true);
                    _btnScan = this.FindControl<Button>("BtnScan");
                    _btnViewList = this.FindControl<Button>("BtnViewList");
                    _btnViewGrid = this.FindControl<Button>("BtnViewGrid");
                    _btnEditMode = this.FindControl<Button>("BtnEditMode");
                    _editModeBanner = this.FindControl<Border>("EditModeBanner");
                    _dragGhostCanvas = this.FindControl<Canvas>("DragGhostCanvas");
                    _overlayScanning = this.FindControl<Grid>("OverlayScanning");
                    _overlayLoading = this.FindControl<Grid>("OverlayLoading");
                    _txtSearch = this.FindControl<TextBox>("TxtSearch");
                    _txtSearchPlaceholder = this.FindControl<TextBlock>("TxtSearchPlaceholder");
                    _txtGpuInfo = this.FindControl<TextBlock>("TxtGpuInfo");
                    _txtGamepadIcon = this.FindControl<Avalonia.Controls.Shapes.Path>("TxtGamepadIcon");
                    _gamesHeaderGrid = this.FindControl<Grid>("GamesHeaderGrid");
                    _pnlHeaderActions = this.FindControl<WrapPanel>("PnlHeaderActions");
                    _pnlHeaderBadges = this.FindControl<WrapPanel>("PnlHeaderBadges");
                    _gamesSearchGrid = this.FindControl<Grid>("GamesSearchGrid");
                    _pnlNoUpscalersFound = this.FindControl<Border>("PnlNoUpscalersFound");
                    _pnlEmptyLibrary = this.FindControl<Border>("PnlEmptyLibrary");
                    _chkHideNoUpscaler = this.FindControl<CheckBox>("ChkHideNoUpscaler");
                    _chkOnlyInstalled = this.FindControl<CheckBox>("ChkOnlyInstalled");
                    _chkOnlyFavorites = this.FindControl<CheckBox>("ChkOnlyFavorites");
                    UpdateGamesHeaderLayout();

                    if (_chkHideNoUpscaler != null) _chkHideNoUpscaler.IsChecked = _componentService.Config.HideGamesWithoutUpscaler;
                    if (_chkOnlyInstalled != null) _chkOnlyInstalled.IsChecked = _componentService.Config.ShowOnlyInstalled;
                    if (_chkOnlyFavorites != null) _chkOnlyFavorites.IsChecked = _componentService.Config.ShowOnlyFavorites;

                    if (_lstGames != null) _lstGames.ItemsSource = _games;
                    if (_lstGamesGrid != null) _lstGamesGrid.ItemsSource = _games;

                    _isGridView = _componentService.Config.PreferGridView;
                    ApplyGameViewMode();

                    _bdToast = this.FindControl<Border>("BdToast");
                    _prgToast = this.FindControl<ProgressBar>("PrgToast");
                    _txtToastMessage = this.FindControl<TextBlock>("TxtToastMessage");
                    _txtToastIcon = this.FindControl<TextBlock>("TxtToastIcon");
                    _bdToastSecondary = this.FindControl<Border>("BdToastSecondary");
                    _txtToastSecondaryMessage = this.FindControl<TextBlock>("TxtToastSecondaryMessage");

                    bool hadSavedGames = LoadSavedGames(_windowLifetimeCts.Token);
                    UpdateEmptyLibraryState();
                    SafeFireAndForget.Run(() => LoadGpuInfoAsync(), context: nameof(MainWindow_Loaded));
                    _compatibilityRefreshTask = RefreshCompatibilityListOnStartupAsync();
                    if (_viewServices.CompatibilityList.IsRefreshInProgress)
                    {
                        CompatibilityListService_RefreshStarted(null, EventArgs.Empty);
                    }
                    SafeFireAndForget.Run(() => ScheduleStartupUpdatesAsync(_windowLifetimeCts.Token), context: nameof(MainWindow_Loaded));

                    var linuxNotice = this.FindControl<Border>("LinuxNotice");
                    if (linuxNotice != null)
                        linuxNotice.IsVisible = _platform.IsLinux();

                    UpdateAnimationsState(_componentService.Config.AnimationsEnabled);

                    var gamepadService = PlatformServiceFactory.CreateGamepadDetectionService();
                    _gamepadHelper = new GamepadNavigationHelper(this, gamepadService);
                    _gamepadHelper.GamepadConnectionChanged += GamepadHelper_GamepadConnectionChanged;
                    _gamepadHelper.GamepadActivity += GamepadHelper_GamepadActivity;

                    // Show welcome/changelog popup when the app version changes (or on first run)
                    if (_componentService.Config.LastSeenAppVersion != App.AppVersion)
                    {
                        DebugWindow.Log($"[Startup] Showing welcome/changelog popup (LastSeenAppVersion={_componentService.Config.LastSeenAppVersion ?? "none"}, current={App.AppVersion}).");
                        var welcome = new WelcomeWindow(this);
                        await welcome.ShowDialog(this);
                        _componentService.Config.LastSeenAppVersion = App.AppVersion;
                        _componentService.SaveConfiguration();
                    }

                    if (_componentService.Config.ForcedSoftwareRenderingActive && !_componentService.Config.NotifiedAboutSoftwareRendering)
                    {
                        var title = GetResourceString("TxtSoftwareRenderingNoticeTitle", "Rendering Mode Changed");
                        var msg = GetResourceString("TxtSoftwareRenderingNoticeMessage", "The program has switched to software rendering mode due to multiple recurring crashes.\n\nYou can return to hardware rendering (recommended) from Settings.");
                        await new ConfirmDialog(this, title, msg, isAlert: true).ShowDialog<bool>(this);
                        _componentService.Config.NotifiedAboutSoftwareRendering = true;
                        _componentService.SaveConfiguration();
                    }

                    // Before the initial scan prompt, so first-time users see the tour before scanning.
                    await ShowQuickTourIfNeededAsync();

                    if (!hadSavedGames)
                    {
                        if (_componentService.Config.HasCompletedInitialScan)
                        {
                            _componentService.Config.HasCompletedInitialScan = false;
                            _componentService.SaveConfiguration();
                        }

                        DebugWindow.Log("[Startup] No saved games found — showing initial scan source prompt.");
                        var prompt = new InitialScanPromptWindow(this, _componentService, isFirstTime: true);
                        var options = await prompt.ShowDialog<InitialScanOptions?>(this);
                        if (options != null)
                        {
                            _componentService.Config.ScanSources = options.ScanSources;
                            _componentService.Config.ScanDriveRoots = options.DriveRoots;
                            _componentService.Config.HasCompletedInitialScan = true;
                            _componentService.SaveConfiguration();
                            await RunScanAsync(options.UpscalerFilter);

                            // Make sure the Compatibility List has finished loading once the very
                            // first scan completes, so the freshly-listed games get their compatibility
                            // badges right away instead of waiting on the unrelated background refresh.
                            if (_compatibilityRefreshTask != null) await _compatibilityRefreshTask;
                        }

                        // Never auto-scan on startup when there are no cached games.
                        return;
                    }

                    // If there are cached games, do not auto-scan on startup.
                    // Scans should only run when the user explicitly clicks Scan Games.
                }
                catch (Exception ex) { DebugWindow.Log($"[MainWindow] Loaded handler failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(MainWindow_Loaded));
            }
        }

        private async Task ShowQuickTourIfNeededAsync()
        {
            if (_componentService.Config.HasSeenQuickTour) return;

            // Loaded fires before the first frame: wait until the main window has actually been painted
            // and startup work has settled, otherwise the tour opens over a black window and stutters in.
            var firstFrame = new TaskCompletionSource();
            RequestAnimationFrame(_ => RequestAnimationFrame(_ => firstFrame.TrySetResult()));
            await firstFrame.Task;
            await Task.Delay(400);
            if (_windowLifetimeCts.IsCancellationRequested) return;

            DebugWindow.Log("[Startup] Showing quick tour.");
            await new QuickTourWindow(this).ShowDialog(this);
            _componentService.Config.HasSeenQuickTour = true;
            _componentService.SaveConfiguration();
        }

        private void GamepadHelper_GamepadConnectionChanged(object? sender, bool isConnected)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_txtGamepadIcon != null)
                {
                    _txtGamepadIcon.Fill = isConnected ?
                        (this.FindResource("BrAccent") as IBrush ?? Brushes.Purple) :
                        (this.FindResource("BrTextSecondary") as IBrush ?? Brushes.Gray);

                    ToolTip.SetTip(_txtGamepadIcon, isConnected ?
                        (this.FindResource("TxtGamepadConnected") as string ?? "Gamepad connected") :
                        (this.FindResource("TxtGamepadDisconnected") as string ?? "Gamepad disconnected"));
                }

                if (!isConnected)
                {
                    ShowMouseCursor();
                    _gamepadHelper?.SwitchToMouseMode();
                }
            });
        }

        private void GamepadHelper_GamepadActivity(object? sender, EventArgs e)
        {
            Dispatcher.UIThread.Post(HideMouseCursorForGamepad);
        }

        private void MainWindow_PointerMoved(object? sender, PointerEventArgs e)
        {
            var position = e.GetPosition(this);

            if (!_isCursorHiddenByGamepad)
            {
                _lastPointerPosition = position;
                return;
            }

            // Avalonia re-hit-tests under a stationary cursor whenever a Popup
            // appears (e.g. opening a ComboBox dropdown with the gamepad),
            // which raises a synthetic PointerMoved with no real mouse motion.
            // Only genuine movement should switch back to mouse mode —
            // otherwise opening a dropdown via gamepad immediately closes it.
            if (_lastPointerPosition is { } last)
            {
                var delta = position - last;
                if (Math.Abs(delta.X) < 1.0 && Math.Abs(delta.Y) < 1.0)
                    return;
            }

            _lastPointerPosition = position;
            ShowMouseCursor();
            _gamepadHelper?.SwitchToMouseMode();
        }

        private void HideMouseCursorForGamepad()
        {
            if (_isCursorHiddenByGamepad) return;

            // If the pointer was resting over a card before controller input,
            // clear stale hover visuals so UI reflects controller mode.
            if (!IsFocusInsideGridHoverActions())
            {
                ClearGridCardHoverVisuals();
            }

            Cursor = new Cursor(StandardCursorType.None);
            _isCursorHiddenByGamepad = true;
        }

        private void ShowMouseCursor()
        {
            if (!_isCursorHiddenByGamepad) return;
            Cursor = new Cursor(StandardCursorType.Arrow);
            _isCursorHiddenByGamepad = false;
        }

        private bool IsFocusInsideGridHoverActions()
        {
            var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            if (focused is not Visual visual) return false;

            return visual.GetVisualAncestors()
                .OfType<Panel>()
                .Any(p => string.Equals(p.Name, "GridCardHoverActions", StringComparison.Ordinal));
        }

        private void ClearGridCardHoverVisuals()
        {
            if (_lstGamesGrid == null) return;

            var cards = _lstGamesGrid.GetVisualDescendants()
                .OfType<Border>()
                .Where(x => x.Classes.Contains("GameGridCard"));

            foreach (var card in cards)
            {
                ToggleGridCardHover(card, false);
            }
        }




































        // ── Pointer-based drag ──────────────────────────────────────────────────










































        // ── Profiles View ─────────────────────────────────────────────────────────















        // ── Profile Editor Inline View ────────────────────────────────────────────

























        // ─────────────────────────────────────────────────────────────────────────





































































        #region Window State Persistence




        #endregion

    }
}

