using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Helpers;
using OptiscalerClient.Views.Presentation;

namespace OptiscalerClient.Views;

public partial class BulkInstallWindow : Window, IGamepadInputHost
{
    private readonly IPlatformCapabilities _platform = PlatformServiceFactory.CreatePlatformCapabilities();
    private IViewServices _viewServices = AppViewServices.Default;
    private readonly ComponentManagementService _componentService;
    private readonly GameInstallationService _installService;
    private readonly IGpuDetectionService? _gpuService;
    private readonly ObservableCollection<BulkGameItem> _gameItems;
    private readonly ObservableCollection<BulkGameItem> _filteredGameItems;
    private List<BulkGameItem> _allGames = new List<BulkGameItem>();
    private bool _isInstalling = false;
    private readonly ProfileManagementService _profileService;
    private Window? _ownerWindow;
    private string? _lastSelectedProfileName;
    private bool _isUpdatingProfiles = false;
    private const string NewProfileTag = "__new_profile__";
    private bool _optiShowingBeta;
    private bool _optiShowingNightly;
    private bool _optiShowingCustom;
    private bool _optiTabInitialized;
    private Fsr4DllVariant _extrasVariant = Fsr4DllVariant.Int8;
    private bool _extrasTabInitialized;
    private GameFrameGenerationSettings _frameGenerationSettings = new()
    {
        Route = FrameGenerationRoute.Disabled,
        Output = FrameGenerationOutput.Auto,
        MultiFrameMode = MultiFrameGenerationMode.Auto
    };
    private GameOutputUpscalerSettings _outputUpscalerSettings = new() { Backend = OutputUpscalerBackend.Default };
    private bool _isUpdatingOutputUpscaler;
    private GameUpscalingQualitySettings _upscalingQualitySettings = new()
    {
        Preset = UpscalingQualityPreset.GameControlled,
        CustomRatio = 1.5
    };
    private bool _isUpdatingUpscalingQuality;
    private bool _qualityCustomHandledForOpen;
    private DlssNrOnAmdService? _dlssNrServiceInstance;
    private DlssNrOnAmdService _dlssNrService => _dlssNrServiceInstance ??= _viewServices.CreateDlssNrService();
    /// <summary>Per-game FG capabilities are a full recursive scan of the game folder, so scanning
    /// every installable game on each Frame Generation click cost seconds. Computed once (in the
    /// background right after the window opens) and reused.</summary>
    private readonly Dictionary<string, FrameGenerationCapabilities> _fgCapabilitiesCache = new();
    private BulkGamepadNavigationHelper? _gamepadHelper;
    private IGamepadInputHost? _suspendedOwnerHost;

    GamepadHelperBase? IGamepadInputHost.GamepadHelper => _gamepadHelper;

    public BulkInstallWindow()
    {
        InitializeComponent();
        DialogDimHelper.Register(this);

        // Initialize fields to avoid nullable warnings
        _componentService = null!;
        _profileService = null!;
        _installService = null!;
        _gpuService = null!;
        _gameItems = new ObservableCollection<BulkGameItem>();
        _filteredGameItems = new ObservableCollection<BulkGameItem>();
    }

    public BulkInstallWindow(
        ComponentManagementService componentService,
        GameInstallationService installService,
        List<Game> games,
        Window? owner = null,
        IViewServices? viewServices = null)
    {
        if (viewServices != null) _viewServices = viewServices;
        InitializeComponent();
        DialogDimHelper.Register(this);
        WindowScreenFitHelper.FitToScreen(this);

        _componentService = componentService;
        _installService = installService;
        _profileService = _viewServices.Profiles;
        _ownerWindow = owner;
        _gameItems = new ObservableCollection<BulkGameItem>();
        _filteredGameItems = new ObservableCollection<BulkGameItem>();

        // Initialize GPU service
        _gpuService = PlatformServiceFactory.CreateGpuDetectionService();

        // Populate games list
        foreach (var game in games.OrderBy(g => g.Name))
        {
            var gameItem = new BulkGameItem
            {
                Game = game,
                Name = game.Name,
                Platform = game.Platform.ToString(),
                CoverPath = game.CoverImageUrl,
                IsInstalled = game.IsOptiscalerInstalled,
                CanInstall = !game.IsOptiscalerInstalled,
                IsSelected = false, // Start with all items unchecked
                OptiscalerVersion = game.OptiscalerVersion,
                IsOptiscalerInstalled = game.IsOptiscalerInstalled
            };

            _gameItems.Add(gameItem);
            _allGames.Add(gameItem);
            _filteredGameItems.Add(gameItem);
        }

        var gamesList = this.FindControl<ItemsControl>("GamesList");
        if (gamesList != null)
        {
            gamesList.ItemsSource = _filteredGameItems;
        }

        // Load versions
        SafeFireAndForget.Run(() => LoadVersionsAsync(), context: nameof(BulkInstallWindow));

        // Update selection count
        UpdateSelectionCount();

        // Subscribe to selection changes
        foreach (var item in _gameItems)
        {
            item.PropertyChanged += GameItem_PropertyChanged;
        }

        // Setup version selection handler
        var cmbOptiVersion = this.FindControl<ComboBox>("CmbOptiVersion");
        if (cmbOptiVersion != null)
        {
            cmbOptiVersion.SelectionChanged += CmbOptiVersion_SelectionChanged;
        }



        // Initialize injection method selector — pre-select the configured default (same "Auto"/
        // unset -> dxgi.dll fallback as ManageGameWindow/MainWindow Quick Install), instead of always
        // starting at index 0 regardless of what's configured in Manage Default Versions.
        var cmbInjectionMethod = this.FindControl<ComboBox>("CmbInjectionMethod");
        if (cmbInjectionMethod != null)
        {
            cmbInjectionMethod.SelectedIndex = 0; // Default to dxgi.dll
            var defaultInjectionMethod = _componentService.Config.DefaultInjectionMethod;
            if (!string.IsNullOrEmpty(defaultInjectionMethod) && !defaultInjectionMethod.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < cmbInjectionMethod.Items.Count; i++)
                {
                    if ((cmbInjectionMethod.Items[i] as ComboBoxItem)?.Tag?.ToString() == defaultInjectionMethod)
                    {
                        cmbInjectionMethod.SelectedIndex = i;
                        break;
                    }
                }
            }
        }

        // Populate FSR 4 Swap versions
        PopulateExtrasComboBox();

        // Populate OptiPatcher versions
        PopulateOptiPatcherComboBox();

        // Populate Fakenvapi versions
        PopulateFakenvapiComboBox();

        // Populate NukemFG versions
        PopulateNukemFGComboBox();

        // Populate profile selector
        PopulateProfileSelector();

        // Populate output upscaler selector
        PopulateOutputUpscalerSelector();

        // Populate upscaling quality selector (seeded from the configured default)
        PopulateUpscalingQualitySelector();

        // Populate DXGI spoofing selector
        PopulateSpoofingComboBox();

        // Populate RenoDX selector (experimental, opt-in)
        PopulateRenodxComboBox();

        // Populate the AMD DLSS Neural Rendering ("Setup NR") selectors (experimental, AMD only)
        PopulateDlssNrOnAmdSection();

        // Seed Frame Generation from the configured default — same clone shape MainWindow Quick
        // Install / ManageGameWindow use. Without this it always started Disabled regardless of what
        // was configured in Manage Default Versions.
        var defaultFgSettings = _componentService.Config.DefaultFrameGenerationSettings;
        if (defaultFgSettings != null)
        {
            _frameGenerationSettings = new GameFrameGenerationSettings
            {
                Route = defaultFgSettings.Route,
                Output = defaultFgSettings.Output,
                MultiFrameMode = defaultFgSettings.MultiFrameMode,
                AdvancedMode = defaultFgSettings.AdvancedMode,
                DynamicTargetFps = defaultFgSettings.DynamicTargetFps,
                NvngxReplacement = defaultFgSettings.NvngxReplacement,
                DlssEnablerVersion = defaultFgSettings.DlssEnablerVersion
            };
        }
        UpdateFrameGenerationSummary();

        // Fade in animation
        var rootPanel = this.FindControl<Panel>("RootPanel");
        if (rootPanel != null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                rootPanel.Transitions = new Avalonia.Animation.Transitions
                {
                    new Avalonia.Animation.DoubleTransition
                    {
                        Property = Panel.OpacityProperty,
                        Duration = TimeSpan.FromMilliseconds(200)
                    }
                };
                rootPanel.Opacity = 1;
            }, DispatcherPriority.Render);
        }

        this.Opened += (s, e) =>
        {
            if (Owner is IGamepadInputHost host)
            {
                _suspendedOwnerHost = host;
                host.SuspendInput();
            }
            if (_gamepadHelper == null)
            {
                _gamepadHelper = new BulkGamepadNavigationHelper(this, this.FindControl<ScrollViewer>("GamesScrollViewer"));
                _gamepadHelper.GamepadModeActiveChanged += OnGamepadModeActiveChanged;

                if (Owner is IGamepadInputHost seedHost)
                    _gamepadHelper.SeedGamepadModeActive(seedHost.IsGamepadModeActive);
            }

            // Warm the FG capability cache in the background so the first Frame Generation click
            // doesn't pay for a recursive scan of every installable game's folder.
            SafeFireAndForget.Run(() => GetCapabilitiesAsync(
                _gameItems.Where(item => item.CanInstall).Select(item => item.Game).ToList(),
                GpuSelectionHelper.GetPreferredGpu(_gpuService, _componentService.Config.DefaultGpuId)),
                context: nameof(BulkInstallWindow));
        };

        this.Closing += (s, e) =>
        {
            // The orchestrator has no cancellation path and may still show dialogs owned by
            // this window; keep it open until the batch finishes instead of crashing later.
            if (_isInstalling) e.Cancel = true;
        };

        this.Closed += (s, e) =>
        {
            if (_suspendedOwnerHost != null)
            {
                _suspendedOwnerHost.ResumeInput();
                _suspendedOwnerHost = null;
            }
            if (_gamepadHelper != null)
                _gamepadHelper.GamepadModeActiveChanged -= OnGamepadModeActiveChanged;
            _gamepadHelper?.Dispose();
            _gamepadHelper = null;
        };
    }

    private void OnGamepadModeActiveChanged(object? sender, bool isGamepadModeActive)
    {
        var txtX = this.FindControl<TextBlock>("TxtCloseIconX");
        var badgeB = this.FindControl<Border>("BadgeCloseGamepadB");
        if (txtX != null) txtX.IsVisible = !isGamepadModeActive;
        if (badgeB != null) badgeB.IsVisible = isGamepadModeActive;
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
















    private async void BtnInstall_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            try
            {
                var progress = new Progress<BulkProgress>(p => Dispatcher.UIThread.Post(() =>
                {
                    if (p.Completed == p.Total && p.Percent >= 100) return;
                    var status = this.FindControl<TextBlock>("TxtProgressStatus");
                    var count = this.FindControl<TextBlock>("TxtProgressCount");
                    var bar = this.FindControl<ProgressBar>("ProgressBar");
                    if (status != null) status.Text = p.Status;
                    if (count != null) count.Text = $"{p.Completed} / {p.Total}";
                    if (bar != null && !bar.IsIndeterminate) bar.Value = p.Percent;
                }));
                await new BulkInstallOrchestrator(new BulkInstallHost(this), _platform, _viewServices).RunAsync(progress);
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[BulkInstall] Install failed: {ex.Message}");
                try
                {
                    if (IsVisible)
                        await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                            UserErrorFormatter.Describe(ex), isAlert: true).ShowDialog<object>(this);
                }
                catch
                {
                    // Window already closing/closed; nothing left to show the error in.
                }
            }
        }
        catch (Exception handlerException)
        {
            SafeFireAndForget.Report(handlerException, context: nameof(BtnInstall_Click));
        }
    }

    private sealed class BulkInstallHost : IBulkInstallHost
    {
        private readonly BulkInstallWindow _window;
        public BulkInstallHost(BulkInstallWindow window) => _window = window;

        public Window Owner => _window;
        public ComponentManagementService Components => _window._componentService;
        public GameInstallationService Installations => _window._installService;
        public IGpuDetectionService? Gpu => _window._gpuService;
        public DlssNrOnAmdService DlssNr => _window._dlssNrService;
        public GameFrameGenerationSettings FrameGeneration => _window._frameGenerationSettings;
        public GameOutputUpscalerSettings OutputUpscaler => _window._outputUpscalerSettings;
        public GameUpscalingQualitySettings UpscalingQuality => _window._upscalingQualitySettings;
        public IReadOnlyList<BulkGameItem> Games => _window._gameItems;
        public string? SetupNrMode => _window.SelectedSetupNrMode;
        public bool IsInstalling { get => _window._isInstalling; set => _window._isInstalling = value; }
        public T? FindControl<T>(string name) where T : Control => _window.FindControl<T>(name);
        public string String(string key, string fallback) => _window.GetResourceString(key, fallback);
        public void RefreshSelection() => _window.UpdateSelectionCount();
        public void Close() => _window.Close();
        public Task RunBulkDllSwapAsync(List<BulkGameItem> games, string version) => _window.RunBulkDllSwapAsync(games, version);
        public GameFrameGenerationSettings CloneFrameGenerationSettings(GameFrameGenerationSettings source) => BulkInstallWindow.CloneFrameGenerationSettings(source);
    }


















    // ── AMD DLSS Neural Rendering ("Setup NR") ──────────────────────────────






























    // (Replaced by unified version earlier)



}

public class BulkGameItem : INotifyPropertyChanged
{
    private bool _isSelected;
    private bool _isInstalled;
    private bool _canInstall;

    public Game Game { get; set; } = null!;
    public string Name { get; set; } = "";
    public string Platform { get; set; } = "";
    public string? CoverPath { get; set; }
    public string? OptiscalerVersion { get; set; }
    public string OptiscalerBadgeText => string.IsNullOrWhiteSpace(OptiscalerVersion)
        ? "✦ OptiScaler"
        : $"✦ OptiScaler {OptiscalerVersion.Trim()}";
    public bool IsOptiscalerInstalled { get; set; }

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                OnPropertyChanged(nameof(IsSelected));
            }
        }
    }

    public bool IsInstalled
    {
        get => _isInstalled;
        set
        {
            if (_isInstalled != value)
            {
                _isInstalled = value;
                OnPropertyChanged(nameof(IsInstalled));
            }
        }
    }

    public bool CanInstall
    {
        get => _canInstall;
        set
        {
            if (_canInstall != value)
            {
                _canInstall = value;
                OnPropertyChanged(nameof(CanInstall));
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected virtual void OnPropertyChanged(string propertyName)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
