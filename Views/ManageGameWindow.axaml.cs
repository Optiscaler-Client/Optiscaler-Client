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
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using OptiscalerClient.Models;
using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using Avalonia.Controls.Shapes;

using Avalonia.Layout;
using OptiscalerClient.Services;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using System.Collections.Generic;
using OptiscalerClient.Helpers;
using OptiscalerClient.Views.Presentation;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace OptiscalerClient.Views
{
    public partial class ManageGameWindow : Window, IGamepadInputHost
    {
        // This window predates GamepadHelperBase and manages its own gamepad
        // polling directly (see InitializeGamepadNavigation), so there is no
        // real helper instance to expose here — only IsGamepadModeActive is
        // overridden below, sourced from _isControllerModeActive instead.
        GamepadHelperBase? IGamepadInputHost.GamepadHelper => null;
        bool IGamepadInputHost.IsGamepadModeActive => _isControllerModeActive;

        private int _gamepadInputSuspensionCount;

        public void SuspendGamepadInput()
        {
            _gamepadInputSuspensionCount++;
        }

        public void ResumeGamepadInput()
        {
            _gamepadInputSuspensionCount = Math.Max(0, _gamepadInputSuspensionCount - 1);
            _ignoreGamepadInputUntilUtc = DateTime.UtcNow.AddMilliseconds(300);
        }

        void IGamepadInputHost.SuspendInput() => SuspendGamepadInput();
        void IGamepadInputHost.ResumeInput() => ResumeGamepadInput();

        private readonly IPlatformCapabilities _platform = PlatformServiceFactory.CreatePlatformCapabilities();
        private IViewServices _viewServices = AppViewServices.Default;
        private readonly Game _game;
        private readonly IGpuDetectionService? _gpuService;
        private Window? _ownerWindow;
        private HashSet<string> _betaVersions = new();
        private HashSet<string> _nightlyVersions = new();
        private HashSet<string> _customVersions = new();
        private bool _optiShowingBeta;
        private bool _optiShowingNightly;
        private bool _optiShowingCustom;
        private string? _optiVersionBeforeAutoNightlySwitch;
        private bool _optiBetaBeforeAutoNightlySwitch;
        private bool _optiCustomBeforeAutoNightlySwitch;
        private bool _optiTabInitialized;
        private bool _renodxHandlerAttached;
        private Fsr4DllVariant _extrasVariant = Fsr4DllVariant.Int8;
        private bool _extrasTabInitialized;
        private ComponentManagementService? _cachedComponentService;
        private DlssNrOnAmdService? _dlssNrServiceInstance;
        private DlssNrOnAmdService _dlssNrService => _dlssNrServiceInstance ??= _viewServices.CreateDlssNrService();
        private DlssNrLinuxWrapperService _dlssNrLinuxWrapperService => _viewServices.DlssNrLinuxWrapper;

        private AmdNrBridgeService _amdNrBridgeService => _viewServices.AmdNrBridge;
        private string? _pendingCoverPath;
        private readonly string? _originalCoverPath;
        private const string NewProfileTag = "__NEW_PROFILE__";
        private bool _isUpdatingProfiles;
        // CmbSetupNr_SelectionChanged deliberately runs for programmatic selections too (its
        // "none" case relies on that). Only the daniel-only warning must not: during initial
        // population the window isn't shown yet, and ShowDialog over a non-visible owner throws.
        private bool _isPopulatingSetupNr;
        private int _danielComboPopulateToken;
        // Set while CmbDlssNrDanielVersion's own selection drives the (hidden) mode selector on Linux:
        // the mode cases must not repopulate that same combo from inside its SelectionChanged —
        // clearing its items mid-event left it empty.
        private bool _modComboDriving;
        private string? _lastSelectedProfileName;
        private string? _defaultProfileName;
        private IGamepadDetectionService? _gamepadService;
        private DateTime _ignoreGamepadInputUntilUtc;
        private bool _isControllerModeActive;
        private bool _isUpdatingUpscalingQuality;
        private bool _qualityCustomHandledForOpen;
        private bool _isUpdatingOutputUpscaler;
        private bool _compatSidebarCollapsed;
        private const double CompatSidebarExpandedWidth = 320;
        private const double CompatSidebarCollapsedWidth = 76; // fits margins + the combined icon/arrow toggle button

        // Right-stick scroll for the compatibility sidebar — read-only content, deliberately not
        // part of the D-pad/left-stick focus navigation (see compatibility_list_sidebar_plan.md).
        private readonly DispatcherTimer _compatSidebarScrollTimer;
        private bool _isRightStickUpHeld;
        private bool _isRightStickDownHeld;
        private double _compatSidebarScrollVelocity;

        public bool NeedsScan { get; private set; }

        // TaskCompletionSource for the corrupt-install-detected modal (3-way: cancel/clean/continue).
        private TaskCompletionSource<string>? _corruptInstallTcs;
        // Set to true when the cleanup modal is opened from the corrupt-install flow.
        // Causes the cleanup Yes/No handlers to resolve _corruptInstallTcs instead of
        // running the cleanup inline, allowing ExecuteInstallAsync to drive the sequence.
        private bool _cleanupIsPreInstall;
        private List<string>? _preInstallCleanupSelectedFiles;

        // TaskCompletionSource for the "which FSR4 files to swap/copy" modal — resolved with the
        // checked filenames on confirm, or null on cancel.
        private TaskCompletionSource<List<string>?>? _fsr4SwapSelectionTcs;

        private static Dictionary<string, string>? _fsrVersionMap;
        private static Dictionary<string, string>? _dlssVersionMap;
        private static Dictionary<string, string>? _xessVersionMap;

        // Set by PopulateCompatibilitySidebar (always runs before PopulateOptiPatcherComboBox —
        // see SetupUI/LoadVersionsAsync ordering in the constructor), reused so the OptiPatcher
        // selector knows whether this game is flagged as needing OptiPatcher.
        private CompatibilityListEntry? _compatEntry;
        private bool _isWaitingForCompatibilityRefresh;
        private bool _isClosed;

        // Points the "View Compatibility List" footer link at this game's own wiki page once
        // PopulateWikiDetailsAsync resolves one, instead of the generic list page.
        private string? _wikiPageUrl;

        // Drives the bouncing-dots animation on the "Fetching game information..." card - same
        // sine-wave bounce (33ms tick, 120° phase offset per dot) as SetQuickInstallLoading in
        // MainWindow, reused here for a consistent loading feel across the app.
        private DispatcherTimer? _wikiFetchDotsTimer;
        private double _wikiFetchDotsPhase;

        // Set once RenderWikiDetails applies the wiki-suggested injection method for the first
        // time this window is open (see ApplySuggestedInjectionMethod), so a later silent refresh
        // of the same wiki page (PopulateWikiDetailsAsync's background cooldown check) never
        // overwrites a selection the user may have since picked by hand.
        private bool _injectionMethodAutoSelected;

        // True once an explicit (non-"Auto") Config.DefaultInjectionMethod pin has been applied in
        // LoadVersionsAsync. Unlike _injectionMethodAutoSelected (reset on every compat-entry render),
        // this never resets for the life of the window, so a global pin always outranks the
        // per-game wiki suggestion instead of being silently overwritten by it.
        private bool _injectionMethodPinnedByConfig;

        // Must match the Tag values on CmbInjectionMethod's ComboBoxItems in the .axaml exactly.
        private static readonly string[] KnownInjectionDllNames =
        {
            "dxgi.dll", "winmm.dll", "d3d12.dll", "dbghelp.dll", "version.dll", "wininet.dll", "winhttp.dll"
        };

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private void PopulateProfileSelector(ProfileManagementService profileService, List<OptiScalerProfile> profiles, string? selectedName = null)
        {
            var cmbProfile = this.FindControl<ComboBox>("CmbProfile");
            if (cmbProfile == null) return;

            _isUpdatingProfiles = true;
            cmbProfile.SelectionChanged -= CmbProfile_SelectionChanged;
            cmbProfile.Items.Clear();

            foreach (var profile in profiles)
            {
                var displayName = profile.Name;
                var item = new ComboBoxItem
                {
                    Content = displayName,
                    Tag = profile
                };
                ToolTip.SetTip(item, profile.Description);
                cmbProfile.Items.Add(item);
            }

            cmbProfile.Items.Add(ComboActionItemHelper.Build(this, "New Profile", NewProfileTag));

            var targetName = selectedName;
            if (string.IsNullOrWhiteSpace(targetName))
            {
                targetName = _defaultProfileName;
                if (string.IsNullOrWhiteSpace(targetName))
                {
                    targetName = profileService.GetDefaultProfile().Name;
                }
            }
            var selectedIndex = profiles.FindIndex(p => p.Name == targetName);
            selectedIndex = selectedIndex >= 0 ? selectedIndex : Math.Max(0, profiles.Count - 1);

            cmbProfile.SelectedIndex = selectedIndex;
            if (profiles.Count > 0 && selectedIndex >= 0)
            {
                _lastSelectedProfileName = profiles[selectedIndex].Name;
            }
            else
            {
                _lastSelectedProfileName = targetName;
            }

            cmbProfile.SelectionChanged += CmbProfile_SelectionChanged;
            _isUpdatingProfiles = false;
        }

        /// <summary>
        /// Populates CmbSpoofing (Spoofing, sitting next to Profile) with Auto/Enabled/Disabled,
        /// preselecting whatever this game's OptiScaler.ini already has set — unlike RenoDX/other
        /// combos, there's no "last choice" to remember here: the ini itself is the source of truth,
        /// so reopening Manage Game always reflects the game's actual current state instead of a
        /// separately-tracked preference. Still needs a SelectionChanged hook (like Profile/Upscaling
        /// Quality/Output Upscaler) so changing it alone offers "Update config only" instead of forcing
        /// a full reinstall — see RefreshInstallActionAvailability.
        /// </summary>
        private void PopulateSpoofingComboBox()
        {
            var cmb = this.FindControl<ComboBox>("CmbSpoofing");
            if (cmb == null) return;

            cmb.SelectionChanged -= CmbSpoofing_SelectionChanged;
            cmb.Items.Clear();
            cmb.Items.Add(new ComboBoxItem { Content = "Auto", Tag = "auto", Classes = { "SentinelOption" } });
            cmb.Items.Add(new ComboBoxItem { Content = "Enabled", Tag = "true" });
            cmb.Items.Add(new ComboBoxItem { Content = "Disabled", Tag = "false" });

            var currentValue = ReadCurrentDxgiSpoofingValue();
            var targetIndex = 0; // Auto, default
            if (!string.IsNullOrEmpty(currentValue))
            {
                for (int i = 0; i < cmb.Items.Count; i++)
                {
                    if (string.Equals((cmb.Items[i] as ComboBoxItem)?.Tag?.ToString(), currentValue, StringComparison.OrdinalIgnoreCase))
                    {
                        targetIndex = i;
                        break;
                    }
                }
            }
            cmb.SelectedIndex = targetIndex;
            cmb.SelectionChanged += CmbSpoofing_SelectionChanged;
        }

        private void CmbSpoofing_SelectionChanged(object? sender, SelectionChangedEventArgs e)
            => RefreshInstallActionAvailability();

        /// <summary>Opens the read-only ini viewer for this game's installed OptiScaler.ini. Only
        /// wired to a button that's already hidden unless _game.IsOptiscalerInstalled (see
        /// UpdateStatus), but re-checks the file directly anyway since install state can go stale
        /// between paints. Surfaces failures via a dialog instead of only DebugWindow.Log — that log
        /// is a no-op whenever the Debug Logs window isn't open, which made every prior failure here
        /// completely silent (button click did nothing, nothing recorded anywhere).</summary>
        private async void BtnViewIni_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var installService = AppServices.Installations;
                    var gameDir = installService.DetermineInstallDirectory(_game);
                    var iniPath = string.IsNullOrWhiteSpace(gameDir) ? null : GameInstallationService.ResolveOptiScalerIniPath(gameDir);

                    if (iniPath == null || !System.IO.File.Exists(iniPath))
                    {
                        DebugWindow.Log($"[ViewIni] OptiScaler.ini not found (gameDir='{gameDir}')");
                        await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                            GetResourceString("TxtViewIniNotFound", "OptiScaler.ini not found for this game."))
                            .ShowDialog<object>(this);
                        return;
                    }

                    var cmbProfile = this.FindControl<ComboBox>("CmbProfile");
                    var currentProfile = (cmbProfile?.SelectedItem as ComboBoxItem)?.Tag as OptiScalerProfile
                        ?? AppServices.Profiles.GetDefaultProfile();

                    var profileService = AppServices.Profiles;

                    await new ViewIniWindow(iniPath, _game, currentProfile, profileService, persistedProfile =>
                    {
                        PopulateProfileSelector(profileService, profileService.GetAllProfiles(forceRefresh: true), persistedProfile.Name);
                        RefreshInstallActionAvailability();
                        SafeFireAndForget.Run(() => ShowToastAsync(GetResourceString("TxtProfileSavedToast", "Profile created and selected successfully.")), context: nameof(BtnViewIni_Click));
                    }).ShowDialog(this);
                }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[ViewIni] Failed to open ini viewer: {ex}");
                    var topFrame = ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim();
                    await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                        $"{GetResourceString("TxtViewIniOpenError", "Could not open the ini viewer:")}\n{ex.GetType().Name}: {ex.Message}\n{topFrame}")
                        .ShowDialog<object>(this);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnViewIni_Click));
            }
        }

        /// <summary>Reads the "Dxgi" key from OptiScaler.ini's [Spoofing] section for this game, if
        /// the game is already installed and the file exists. Null if not found/not installed —
        /// PopulateSpoofingComboBox then falls back to "Auto".</summary>
        private string? ReadCurrentDxgiSpoofingValue()
        {
            try
            {
                var installService = AppServices.Installations;
                var gameDir = installService.DetermineInstallDirectory(_game);
                if (string.IsNullOrWhiteSpace(gameDir)) return null;

                var iniPath = GameInstallationService.ResolveOptiScalerIniPath(gameDir);
                if (!System.IO.File.Exists(iniPath)) return null;

                var inSpoofingSection = false;
                foreach (var raw in System.IO.File.ReadAllLines(iniPath))
                {
                    var line = raw.Trim();
                    if (line.StartsWith("[") && line.EndsWith("]"))
                    {
                        inSpoofingSection = line.Equals("[Spoofing]", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }
                    if (!inSpoofingSection) continue;

                    var idx = line.IndexOf('=');
                    if (idx < 0) continue;
                    var key = line[..idx].Trim();
                    if (!key.Equals("Dxgi", StringComparison.OrdinalIgnoreCase)) continue;
                    return line[(idx + 1)..].Trim();
                }
                return null;
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[Spoofing] Failed to read current Dxgi value: {ex.Message}");
                return null;
            }
        }

        /// <summary>Whether ReShade looks installed for this game — used to skip the "ReShade not
        /// detected" warning before installing RenoDX. Checks gameDir first (ReShade.ini /
        /// reshade-shaders next to the executable, same as the official Windows installer), then
        /// falls back to the community reshade-linux.sh convention on non-Windows: that script keeps
        /// ReShade's config/shaders in a separate location entirely (~/.reshade by default,
        /// overridable via the MAIN_PATH env var it also reads), not inside the game folder — so the
        /// Windows-style check alone always misses a correctly-installed Linux/Proton setup.</summary>
        internal static bool IsReshadeInstalledForGame(string? gameDir)
        {
            if (!string.IsNullOrWhiteSpace(gameDir) &&
                (File.Exists(System.IO.Path.Combine(gameDir, "ReShade.ini")) ||
                 Directory.Exists(System.IO.Path.Combine(gameDir, "reshade-shaders"))))
                return true;

            if (!PlatformServiceFactory.CreatePlatformCapabilities().IsWindows())
            {
                var altPath = Environment.GetEnvironmentVariable("MAIN_PATH");
                if (string.IsNullOrWhiteSpace(altPath))
                {
                    var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                    if (!string.IsNullOrWhiteSpace(home))
                        altPath = System.IO.Path.Combine(home, ".reshade");
                }
                if (!string.IsNullOrWhiteSpace(altPath) && Directory.Exists(altPath))
                    return true;
            }

            return false;
        }

        private void CmbProfile_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_isUpdatingProfiles) return;
            if (sender is not ComboBox cmbProfile) return;
            if (cmbProfile.SelectedItem is not ComboBoxItem item) return;

            if (item.Tag is OptiScalerProfile profile)
            {
                _lastSelectedProfileName = profile.Name;
                RefreshInstallActionAvailability();
                return;
            }

            if (item.Tag is string tag && tag == NewProfileTag)
            {
                var profileService = AppServices.Profiles;
                var profiles = profileService.GetAllProfiles();
                var fallbackName = _lastSelectedProfileName
                    ?? _defaultProfileName
                    ?? profileService.GetDefaultProfile().Name;
                var fallbackIndex = profiles.FindIndex(p => p.Name == fallbackName);

                _isUpdatingProfiles = true;
                cmbProfile.SelectedIndex = fallbackIndex >= 0 ? fallbackIndex : 0;
                _isUpdatingProfiles = false;

                this.Close();
                if (_ownerWindow is MainWindow mainWindow)
                    mainWindow.NavigateToProfiles();
            }
        }

        // Avalonia requires an empty parameterless constructor for XAML initialization
        public ManageGameWindow()
        {
            InitializeComponent();
            DialogDimHelper.Register(this);
            _game = null!;
            _gpuService = null!;
            _compatSidebarScrollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _compatSidebarScrollTimer.Tick += CompatSidebarScrollTimer_Tick;
        }

        public ManageGameWindow(Window owner, Game game, IViewServices? viewServices = null)
        {
            if (viewServices != null) _viewServices = viewServices;
            InitializeComponent();
            DialogDimHelper.Register(this);
            WindowScreenFitHelper.FitToScreen(this);
            _game = game;
            _ownerWindow = owner;
            _originalCoverPath = game.CoverImageUrl;

            // Frameless centering logic
            this.Opacity = 0;
            if (owner != null)
            {
                var scaling = owner.DesktopScaling;
                double dialogW = 960 * scaling;
                double dialogH = 660 * scaling; // estimate — window uses SizeToContent="Height"

                var x = owner.Position.X + (owner.Bounds.Width * scaling - dialogW) / 2;
                var y = owner.Position.Y + (owner.Bounds.Height * scaling - dialogH) / 2;

                this.Position = new PixelPoint((int)Math.Max(0, x), (int)Math.Max(0, y));
            }

            _gpuService = PlatformServiceFactory.CreateGpuDetectionService();
            _gamepadService = PlatformServiceFactory.CreateGamepadDetectionService();
            _ignoreGamepadInputUntilUtc = DateTime.UtcNow.AddMilliseconds(350);
            _compatSidebarScrollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _compatSidebarScrollTimer.Tick += CompatSidebarScrollTimer_Tick;

            InitializeCoverAmbience();
            SetupUI();
            InitializeGamepadNavigation();

            // Start already in whatever mode the owner window was in, instead
            // of always defaulting to mouse mode until the user presses
            // something inside this new dialog — see
            // gamepad_implementation_log.md, section 25.
            if (owner is IGamepadInputHost ownerHost)
                SetControllerModeActive(ownerHost.IsGamepadModeActive);

            this.Closed += ManageGameWindow_Closed;
            this.AddHandler(InputElement.PointerMovedEvent, ManageGameWindow_PointerMoved, handledEventsToo: true);

            // Before the drag wiring below: on small screens the window fills the work area and
            // isn't movable.
            InitializeResponsiveLayout(owner);

            // Re-bind TitleBar dragging and Close button
            var titleBar = this.FindControl<Border>("TitleBar");
            if (titleBar != null && !_fillsScreen)
            {
                WindowDragHelper.EnableDrag(this, titleBar);
            }

            SetupCompatSidebarToggle();

            this.Opened += (s, e) =>
            {
                this.Opacity = 1;
                var rootPanel = this.FindControl<Panel>("RootPanel");
                if (rootPanel != null)
                {
                    AnimationHelper.SetupPanelTransition(rootPanel);
                    rootPanel.Opacity = 1;
                }
            };

            // The settings column this cap is measured against keeps changing after Opened —
            // versions load asynchronously, panels show and hide per game — so re-evaluate it on
            // every layout pass rather than only once.
            this.LayoutUpdated += (_, _) => ApplyCompatSidebarCap();

            SafeFireAndForget.Run(() => LoadVersionsAsync(), context: nameof(CmbProfile_SelectionChanged));
        }








































        // ── OptiScaler tab selector ──────────────────────────────────────────


































































        // ── Right-stick scroll for the compatibility sidebar ────────────────────
        // Mirrors the held-state + accelerating DispatcherTimer pattern already used in
        // Helpers/GamepadDialogNavigationHelper.cs, scoped to ScrollCompatSidebar only.








































        private async Task ExecuteInstallAsync(bool isManualMode)
        {
            // Facade: state and install sequencing now live in ManageGamePresenter.
            await new ManageGamePresenter(new ManageGameHost(this), _platform, _viewServices).RunAsync(isManualMode);
        }

        private sealed class ManageGameHost : IManageGameHost
        {
            private readonly ManageGameWindow _window;
            public ManageGameHost(ManageGameWindow window) => _window = window;

            public Window Owner => _window;
            public Game Game => _window._game;
            public DlssNrOnAmdService DlssNr => _window._dlssNrService;
            public IGpuDetectionService? Gpu => _window._gpuService;
            public HashSet<string> CustomVersions => _window._customVersions;
            public List<string>? PreInstallCleanupSelectedFiles
            {
                get => _window._preInstallCleanupSelectedFiles;
                set => _window._preInstallCleanupSelectedFiles = value;
            }
            public ComponentManagementService Components => _window._viewServices.Components;
            public GameInstallationService Installations => _window._viewServices.Installations;
            public FrameGenerationConfigurationService FrameGeneration => _window._viewServices.FrameGeneration;
            public IStorageProvider StorageProvider => _window.StorageProvider;
            public T? FindControl<T>(string name) where T : Control => _window.FindControl<T>(name);
            public string String(string key, string fallback) => _window.GetResourceString(key, fallback);
            public void UpdateStatus() => _window.UpdateStatus();
            public Task ShowToastAsync(string message) => _window.ShowToastAsync(message);
            public Task ExecuteDllSwapAsync(bool isManualMode, string? extrasVersion, string? gameDir = null) => _window.ExecuteDllSwapAsync(isManualMode, extrasVersion!, gameDir);
            public Task<bool> ConfirmAntiCheatRiskAsync() => _window.ConfirmAntiCheatRiskAsync();
            public bool IsOptiScalerNoneSelected() => _window.IsOptiScalerNoneSelected();
            public string? ResolveDanielModGameDir() => _window.ResolveDanielModGameDir();
            public Task<bool> UninstallLinuxForkAsync(string gameDir) => _window.UninstallLinuxForkAsync(gameDir);
            public Task<(bool Success, string? GameDir)> ExecuteLinuxWrapperInstallAsync(bool isModeB, bool isManualMode) => _window.ExecuteLinuxWrapperInstallAsync(isModeB, isManualMode);
            public Task<bool> PrepareAmdNrBridgeVersionAsync() => _window.PrepareAmdNrBridgeVersionAsync();
            public Task<string?> DownloadAndStageDanielModAsync(string version) => _window.DownloadAndStageDanielModAsync(version);
            public Task CancelStagedDanielModInstallAsync(bool requiresElevation = false) => _window.CancelStagedDanielModInstallAsync(requiresElevation);
            public Task<bool> RunDanielModAutoInstallAsync(bool isModeB) => _window.RunDanielModAutoInstallAsync(isModeB);
            public void SetOptiScalerControlsLocked(bool locked) => _window.SetOptiScalerControlsLocked(locked);
            public Task ExecuteHelixSRInstallAsync(bool isManualMode) => _window.ExecuteHelixSRInstallAsync(isManualMode);
            public bool HasDlssgSm86PendingInstall() => _window.HasDlssgSm86PendingInstall();
            public Task RunDlssgSm86StandaloneInstallAsync(bool isManualMode) => _window.RunDlssgSm86StandaloneInstallAsync(isManualMode);
            public Task<string> ShowCorruptInstallWarningAsync() => _window.ShowCorruptInstallWarningAsync();
            public Task<bool> RemoveDeselectedDlssgSm86Async() => _window.RemoveDeselectedDlssgSm86Async();
            public bool NeedsScan { get => _window.NeedsScan; set => _window.NeedsScan = value; }
            public string ResolveRenodxGameKey() => _window.ResolveRenodxGameKey();
            public bool IsReshadeInstalledForGame(string? gameDir) => ManageGameWindow.IsReshadeInstalledForGame(gameDir);
            public Task<List<string>?> ShowFsr4SwapSelectionAsync(List<(string FileName, string EffectLabel, bool ExistsAtDestination)> options) => _window.ShowFsr4SwapSelectionAsync(options);
            public Task<bool> RunDlssgSm86InstallStepAsync(string? targetDirectory, bool showToast) => _window.RunDlssgSm86InstallStepAsync(targetDirectory, showToast);
            public Task<bool> ApplyAmdNrBridgeAfterIniWriteAsync(string gameDir) => _window.ApplyAmdNrBridgeAfterIniWriteAsync(gameDir);
            public void LoadComponents() => _window.LoadComponents();
        }


































        // ── Corrupt-install-detected modal handlers ───────────────────────────────────────────












































    }
}
