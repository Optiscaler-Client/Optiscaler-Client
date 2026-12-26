using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.VisualTree;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using OptiscalerClient.Services;

namespace OptiscalerClient.Views
{
    public partial class CacheManagementWindow : Window, IGamepadInputHost
    {
        private static readonly FontFamily IconFont = new("avares://OptiscalerClient/assets/FluentSystemIcons-Regular.ttf#FluentSystemIcons-Regular");
        private readonly IPlatformCapabilities _platform = PlatformServiceFactory.CreatePlatformCapabilities();
        private IViewServices _viewServices = AppViewServices.Default;
        private readonly ComponentManagementService _componentService;
        private DlssNrOnAmdService? _dlssNrServiceInstance;
        private DlssNrOnAmdService _dlssNrService => _dlssNrServiceInstance ??= _viewServices.CreateDlssNrService();
        private DlssNrLinuxWrapperService _dlssNrLinuxWrapperService => _viewServices.DlssNrLinuxWrapper;
        private AmdNrBridgeService _amdNrBridgeService => _viewServices.AmdNrBridge;
        private bool _isAnimatingClose;
        private string _currentSection = "opti";
        private string _currentOptiTab = "opti-stable";
        private string _currentFsr4Tab = "fsr4-mirror"; // "fsr4-mirror" | "fsr4-custom"
        private string _currentFsr4Variant = "fsr4-int8";   // "fsr4-int8"   | "fsr4-fp8"
        private string _currentDlssTab = "dlss-mirror"; // "dlss-mirror" | "dlss-custom"
        private GamepadDialogNavigationHelper? _gamepadHelper;
        private IGamepadInputHost? _suspendedOwnerHost;

        GamepadHelperBase? IGamepadInputHost.GamepadHelper => _gamepadHelper;

        public CacheManagementWindow()
        {
            InitializeComponent();
            DialogDimHelper.Register(this);
            _componentService = _viewServices.Components;
        }

        public CacheManagementWindow(Window owner)
            : this(owner, "opti", null)
        {
        }

        public CacheManagementWindow(string initialSection, IViewServices? viewServices = null)
        {
            if (viewServices != null) _viewServices = viewServices;
            InitializeComponent();
            DialogDimHelper.Register(this);
            WindowScreenFitHelper.FitToScreen(this);
            _componentService = _viewServices.Components;
            _currentSection = initialSection;

            this.Opened += (s, e) =>
            {
                if (Owner is IGamepadInputHost host)
                {
                    _suspendedOwnerHost = host;
                    host.SuspendInput();
                }
                this.Opacity = 1;
                var rootPanel = this.FindControl<Panel>("RootPanel");
                if (rootPanel != null)
                {
                    AnimationHelper.SetupPanelTransition(rootPanel);
                    rootPanel.Opacity = 1;
                }
                if (_gamepadHelper == null)
                {
                    _gamepadHelper = new GamepadDialogNavigationHelper(this, this.FindControl<ScrollViewer>("CacheContentScrollViewer"));
                    _gamepadHelper.CustomNavigationHandler = OnGamepadNavigation;
                    _gamepadHelper.GamepadModeActiveChanged += OnGamepadModeActiveChanged;

                    if (Owner is IGamepadInputHost seedHost)
                        _gamepadHelper.SeedGamepadModeActive(seedHost.IsGamepadModeActive);
                }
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

            BuildSidebar();
            ShowSection(_currentSection);
            UpdateSidebarSelection(_currentSection);
            UpdateCacheInfo();
        }

        private void OnGamepadModeActiveChanged(object? sender, bool isGamepadModeActive)
        {
            var txtX = this.FindControl<TextBlock>("TxtCloseIconX");
            var badgeB = this.FindControl<Border>("BadgeCloseGamepadB");
            if (txtX != null) txtX.IsVisible = !isGamepadModeActive;
            if (badgeB != null) badgeB.IsVisible = isGamepadModeActive;
        }

        private bool OnGamepadNavigation(GamepadButton button)
        {
            var topLevel = TopLevel.GetTopLevel(this);
            var focused = topLevel?.FocusManager?.GetFocusedElement() as Visual;
            if (focused == null) return false;

            var sidebar = this.FindControl<StackPanel>("CacheSidebar");
            var contentArea = this.FindControl<StackPanel>("CacheContentArea");

            bool isInSidebar = sidebar != null && focused.GetVisualAncestors().Contains(sidebar);
            bool isInContent = contentArea != null && focused.GetVisualAncestors().Contains(contentArea);

            if (button == GamepadButton.DPadRight || button == GamepadButton.ThumbLeftRight)
            {
                if (isInSidebar && contentArea != null)
                {
                    var firstFocusable = contentArea.GetVisualDescendants().OfType<InputElement>().FirstOrDefault(x => x.Focusable && x.IsEffectivelyVisible);
                    if (firstFocusable != null)
                    {
                        firstFocusable.Focus(NavigationMethod.Directional);
                        return true;
                    }
                }
            }
            else if (button == GamepadButton.DPadLeft || button == GamepadButton.ThumbLeftLeft)
            {
                if (isInContent && sidebar != null)
                {
                    // Focus the currently selected sidebar button, or just the first button
                    var selectedBtn = sidebar.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Tag as string == _currentSection);
                    if (selectedBtn != null)
                    {
                        selectedBtn.Focus(NavigationMethod.Directional);
                        return true;
                    }
                }
            }
            else if (button == GamepadButton.A)
            {
                if (isInSidebar && focused is Button btn)
                {
                    bool alreadyActive = btn.Tag as string == _currentSection;

                    btn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

                    // First 'A' on a section only switches to it, keeping
                    // focus in the sidebar (matches the rest of the app's
                    // sidebar convention). Only jump into content if this
                    // section was already the active one — same as DPadRight.
                    if (alreadyActive && contentArea != null)
                    {
                        var firstFocusable = contentArea.GetVisualDescendants().OfType<InputElement>().FirstOrDefault(x => x.Focusable && x.IsEffectivelyVisible);
                        firstFocusable?.Focus(NavigationMethod.Directional);
                    }
                    return true;
                }
            }

            return false;
        }

        public CacheManagementWindow(Window owner, string initialSection = "opti", IViewServices? viewServices = null)
        {
            if (viewServices != null) _viewServices = viewServices;
            InitializeComponent();
            DialogDimHelper.Register(this);
            WindowScreenFitHelper.FitToScreen(this);
            _componentService = _viewServices.Components;
            _currentSection = initialSection;

            this.Opacity = 0;

            var titleBar = this.FindControl<Border>("TitleBar");
            if (titleBar != null)
                titleBar.PointerPressed += (s, e) => this.BeginMoveDrag(e);

            this.Opened += (s, e) =>
            {
                if (Owner is IGamepadInputHost host)
                {
                    _suspendedOwnerHost = host;
                    host.SuspendInput();
                }
                this.Opacity = 1;
                var rootPanel = this.FindControl<Panel>("RootPanel");
                if (rootPanel != null)
                {
                    AnimationHelper.SetupPanelTransition(rootPanel);
                    rootPanel.Opacity = 1;
                }
                if (_gamepadHelper == null)
                {
                    _gamepadHelper = new GamepadDialogNavigationHelper(this, this.FindControl<ScrollViewer>("CacheContentScrollViewer"));
                    _gamepadHelper.CustomNavigationHandler = OnGamepadNavigation;
                    _gamepadHelper.GamepadModeActiveChanged += OnGamepadModeActiveChanged;

                    if (Owner is IGamepadInputHost seedHost)
                        _gamepadHelper.SeedGamepadModeActive(seedHost.IsGamepadModeActive);
                }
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

            BuildSidebar();
            ShowSection(_currentSection);
            UpdateSidebarSelection(_currentSection);
            UpdateCacheInfo();
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private static string Resource(string key, string fallback) =>
            Application.Current?.FindResource(key) as string ?? fallback;

        // ── Sidebar ──────────────────────────────────────────────────────────

        private void BuildSidebar()
        {
            var sidebar = this.FindControl<StackPanel>("CacheSidebar");
            if (sidebar == null) return;

            sidebar.Children.Clear();

            // ── OptiScaler (single entry — Stable/Beta/Nightly/Custom shown as tabs in content) ──
            sidebar.Children.Add(CreateTopButton("opti", Resource("TxtOptiScalerLbl", "OptiScaler"), "\uEB8C"));

            // ── OptiPatcher ──────────────────────────────────────────────────
            sidebar.Children.Add(CreateTopButton("optipatcher", Resource("TxtOptiPatcherLbl", "OptiPatcher"), "\uE8D7"));

            // ── FSR 4 DLL ───────────────────────────────────────────────────
            sidebar.Children.Add(CreateTopButton("fsr4", Resource("TxtCacheSidebarFsr4Dll", "FSR 4 DLL"), "\uE726"));

            // ── fakenvapi ────────────────────────────────────────────────────
            sidebar.Children.Add(CreateTopButton("fakenvapi", Resource("TxtCacheSidebarFakenvapi", "Fakenvapi"), "\uF193"));

            // ── nukemfg ──────────────────────────────────────────────────────
            sidebar.Children.Add(CreateTopButton("nukemfg", Resource("TxtCacheSidebarNukemFg", "NukemFG"), "\uE619"));

            // ── HelixSR ──────────────────────────────────────────────────────
            sidebar.Children.Add(CreateTopButton("helixsr", Resource("TxtCacheSidebarHelixSr", "HelixSR"), "\uE619"));

            // ── DLSS Enabler ─────────────────────────────────────────────────
            sidebar.Children.Add(CreateTopButton("dlss-enabler",
                Application.Current?.FindResource("TxtDlssEnabler") as string ?? "DLSS Enabler", "\uF4B6"));

            // ── Streamline (auto-downloaded, list + delete only) ─────────────
            sidebar.Children.Add(CreateTopButton("streamline",
                Application.Current?.FindResource("TxtStreamline") as string ?? "Streamline", "\uE7F7"));

            // \u2500\u2500 RenoDX (experimental, opt-in \u2014 hidden entirely unless the switch is on) \u2500\u2500\u2500\u2500\u2500\u2500\u2500
            if (_componentService.Config.ShowExperimentalFeatures)
            {
                sidebar.Children.Add(CreateTopButton("renodx",
                    Application.Current?.FindResource("TxtRenodxLbl") as string ?? "RenoDX", "\uE712"));
            }

            // \u2500\u2500 "Setup NR" / danielblnc's AMD mod downloads (experimental, opt-in) \u2500\u2500
            // No longer Windows-only \u2014 ManageGameWindow now offers a manual/Wine install path on
            // Linux too (see UpdateStatus's Auto Install hide + DlssNrOnAmdWizardWindow's Linux
            // instructions), so these cached downloads need to be manageable there as well.
            if (_componentService.Config.ShowExperimentalFeatures)
            {
                sidebar.Children.Add(CreateTopButton("dlssnronamd",
                    Application.Current?.FindResource("TxtSetupNr") as string ?? "Setup NR", "\uE8B0"));

                // The one-time nvngx_dlssnr.dll cache Setup NR needs (see DlssNrOnAmdService) is its
                // own machine-wide file, not a per-version download like the list above \u2014 a dedicated
                // page so it can be added/updated/removed without going through Setup NR again.
                sidebar.Children.Add(CreateTopButton("nvngxdlssnr",
                    Application.Current?.FindResource("TxtSetupNrNvngxPageLbl") as string ?? "nvngx_dlssnr.dll", "\uF4D3"));

                // guentra/DLSS-NR-on-AMD-Linux's cached tar.gz downloads (Linux-only) are listed
                // inside "dlssnronamd" itself, under their own divider \u2014 see RenderDlssNrOnAmd \u2014
                // instead of getting a separate sidebar page.
            }

            // dlssg_for_sm86 builds (experimental, Windows only — see CacheManagementWindow.DlssgSm86.cs)
            if (IsDlssgSm86CacheSectionAvailable())
            {
                sidebar.Children.Add(CreateTopButton("dlssgsm86",
                    Application.Current?.FindResource("TxtDlssgSm86Title") as string ?? "DLSS FG (RTX 20/30)", ""));
            }

            // Section rendering/selection is the caller's responsibility (each constructor calls
            // ShowSection(_currentSection)/UpdateSidebarSelection(_currentSection) right after
            // BuildSidebar()). Doing it here too used to clobber a requested initialSection other
            // than "opti", since ShowSection mutates _currentSection as a side effect.
        }



        private Button CreateTopButton(string sectionId, string label, string icon)
        {
            var btn = new Button
            {
                Tag = sectionId,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(12, 10),
                Margin = new Thickness(0, 0, 0, 4),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(6)
            };

            var stack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            stack.Children.Add(new TextBlock
            {
                Text = icon,
                FontFamily = IconFont,
                FontSize = 15,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = this.FindResource("BrTextSecondary") as IBrush
            });
            stack.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = this.FindResource("BrTextSecondary") as IBrush
            });

            btn.Content = stack;
            btn.Click += (s, e) => { ShowSection(sectionId); UpdateSidebarSelection(sectionId); };
            return btn;
        }

        private void UpdateSidebarSelection(string sectionId)
        {
            _currentSection = sectionId;

            var sidebar = this.FindControl<StackPanel>("CacheSidebar");
            if (sidebar == null) return;

            var activeBg = this.FindResource("BrBgCard") as IBrush ?? Brushes.DimGray;
            var inactiveBg = Brushes.Transparent;
            var activeFg = this.FindResource("BrTextPrimary") as IBrush ?? Brushes.White;
            var inactiveFg = this.FindResource("BrTextSecondary") as IBrush ?? Brushes.Gray;

            void StyleBtn(Button b)
            {
                bool active = b.Tag?.ToString() == sectionId;
                b.Background = active ? activeBg : inactiveBg;
                if (b.Content is StackPanel sp)
                    foreach (var tb in sp.Children.OfType<TextBlock>())
                        tb.Foreground = active ? activeFg : inactiveFg;
            }

            foreach (var child in sidebar.Children)
            {
                if (child is Button topBtn)
                    StyleBtn(topBtn);
            }
        }


        // ── Content rendering ─────────────────────────────────────────────────

        private void ShowSection(string sectionId)
        {
            _currentSection = sectionId;

            var content = this.FindControl<StackPanel>("CacheContentArea");
            if (content == null) return;

            content.Children.Clear();

            switch (sectionId)
            {
                case "opti": RenderOptiScalerWithTabs(content); break;
                case "optipatcher": RenderOptiPatcher(content); break;
                case "fsr4": RenderFsr4WithTabs(content); break;
                case "fakenvapi": RenderFakenvapi(content); break;
                case "nukemfg": RenderNukemfg(content); break;
                case "helixsr": RenderHelixSR(content); break;
                case "dlss-enabler": RenderDlssEnablerWithTabs(content); break;
                case "streamline": RenderStreamline(content); break;
                case "renodx": RenderRenodx(content); break;
                case "dlssnronamd": RenderDlssNrOnAmd(content); break;
                case "nvngxdlssnr": RenderNvngxDlssNr(content); break;
                case "dlssgsm86": RenderDlssgSm86(content); break;
            }
        }

        // ── OptiScaler unified view with tabs ────────────────────────────────

        private void RenderOptiScalerWithTabs(StackPanel content)
        {
            // Total across every channel (Stable/Beta/Nightly/Custom/Modded combined), not just the
            // active tab — switching tabs shouldn't make the number on top jump around.
            var totalBytes = _componentService.GetDownloadedOptiScalerVersions()
                .Sum(v => GetDirectorySizeBytes(_componentService.GetOptiScalerCachePath(v)));
            content.Children.Add(CreateTotalSizeBadge(totalBytes));

            // ── Tab bar ──────────────────────────────────────────────────────
            var tabGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*"),
                Margin = new Thickness(0, 0, 0, 16)
            };

            var tabs = new[] { "opti-stable", "opti-beta", "opti-nightly", "opti-custom", "opti-modded" };
            var tabLabels = new[]
            {
                Resource("TxtCacheTabStable", "Stable"),
                Resource("TxtCacheTabBeta", "Beta"),
                Resource("TxtCacheTabNightly", "Nightly"),
                Resource("TxtTabCustom", "Custom"),
                Resource("TxtCacheTabModded", "Modded")
            };
            var tabButtons = new Button[tabs.Length];

            for (int i = 0; i < tabs.Length; i++)
            {
                int idx = i; // capture for lambda
                var btn = new Button
                {
                    Content = tabLabels[idx],
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    FontSize = 11,
                    Padding = new Thickness(8, 5),
                    Margin = new Thickness(idx == 0 ? 0 : 2, 0, idx == tabs.Length - 1 ? 0 : 2, 0)
                };
                btn.Classes.Add(_currentOptiTab == tabs[idx] ? "BtnPrimary" : "BtnSecondary");
                tabButtons[idx] = btn;

                btn.Click += (s, e) =>
                {
                    _currentOptiTab = tabs[idx];
                    // Re-render the whole opti section so tabs update
                    ShowSection("opti");
                };

                Grid.SetColumn(btn, i);
                tabGrid.Children.Add(btn);
            }

            content.Children.Add(tabGrid);

            // ── Tab content ──────────────────────────────────────────────────
            switch (_currentOptiTab)
            {
                case "opti-stable":
                    RenderOptiScalerVersions(content, showBeta: false);
                    break;
                case "opti-beta":
                    RenderOptiScalerVersions(content, showBeta: true);
                    break;
                case "opti-nightly":
                    RenderOptiScalerVersions(content, showBeta: false, showNightly: true);
                    break;
                case "opti-custom":
                    RenderOptiScalerCustom(content);
                    break;
                case "opti-modded":
                    RenderOptiScalerModded(content);
                    break;
            }
        }

        /// <summary>Kept out of the plain "Custom" tab and shown in their own "Modded" tab instead,
        /// since they're a distinct source — see ComponentManagementService.IsAmdWrapperVersion.</summary>
        private static bool IsAmdWrapperVersion(string version) =>
            ComponentManagementService.IsAmdWrapperVersion(version);

        private void RenderOptiScalerVersions(StackPanel content, bool showBeta, bool showNightly = false)
        {
            var allVersions = _componentService.GetDownloadedOptiScalerVersions();
            var betaSet = _componentService.BetaVersions;
            var nightlySet = _componentService.NightlyVersions;
            var customSet = _componentService.CustomVersions;

            var filtered = allVersions.Where(v =>
            {
                if (customSet.Contains(v)) return false;
                return betaSet.Contains(v) == showBeta && nightlySet.Contains(v) == showNightly;
            }).ToList();

            if (filtered.Count == 0)
            {
                content.Children.Add(MakeEmptyLabel(Resource("TxtCacheNoVersionsCached", "No versions cached.")));
                return;
            }

            foreach (var ver in filtered)
                content.Children.Add(CreateVersionCard(ver, CacheKind.OptiScaler, sizeBytes: GetDirectorySizeBytes(_componentService.GetOptiScalerCachePath(ver))));
        }

        /// <summary>OptiScaler builds from Setup NR's "Mod + OptiScaler" community wrapper — see
        /// <see cref="IsAmdWrapperVersion"/>. List + delete only, same shape as Streamline's tab:
        /// these are never manually imported, only downloaded through Setup NR.</summary>
        private void RenderOptiScalerModded(StackPanel content)
        {
            var customSet = _componentService.CustomVersions;
            var filtered = _componentService.GetDownloadedOptiScalerVersions()
                .Where(v => customSet.Contains(v) && IsAmdWrapperVersion(v))
                .ToList();

            if (filtered.Count == 0)
            {
                content.Children.Add(MakeEmptyLabel(
                    Application.Current?.FindResource("TxtNoModdedVersions") as string ?? "No modded versions cached."));
                return;
            }

            foreach (var ver in filtered)
                content.Children.Add(CreateVersionCard(ver, CacheKind.OptiScaler, sizeBytes: GetDirectorySizeBytes(_componentService.GetOptiScalerCachePath(ver))));
        }


        private void RenderOptiScalerCustom(StackPanel content)
        {
            // Import button
            var importRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(0, 0, 0, 16) };
            var txtStatus = new TextBlock
            {
                Name = "TxtImportStatus",
                FontSize = 11,
                Foreground = this.FindResource("BrAccent") as IBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            var btnImport = new Button
            {
                Name = "BtnImportCustom",
                Content = Application.Current?.FindResource("TxtImportArchive") as string ?? "Import Archive",
                Padding = new Thickness(12, 5),
                FontSize = 11
            };
            btnImport.Classes.Add("BtnBase");
            btnImport.Click += BtnImportCustom_Click;

            importRow.Children.Add(txtStatus);
            Grid.SetColumn(txtStatus, 1);
            importRow.Children.Add(btnImport);
            Grid.SetColumn(btnImport, 2);
            content.Children.Add(importRow);

            // Warning banner
            content.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse("#1AFF9800")),
                BorderBrush = new SolidColorBrush(Color.Parse("#FF9800")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8),
                Margin = new Thickness(0, 0, 0, 12),
                Child = new TextBlock
                {
                    Text = Application.Current?.FindResource("TxtCustomVersionWarning") as string ?? "",
                    Foreground = new SolidColorBrush(Color.Parse("#FF9800")),
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap
                }
            });

            var customSet = _componentService.CustomVersions;
            var allDownloaded = _componentService.GetDownloadedOptiScalerVersions();
            var filtered = allDownloaded.Where(v => customSet.Contains(v) && !IsAmdWrapperVersion(v)).ToList();

            if (filtered.Count == 0)
            {
                content.Children.Add(MakeEmptyLabel(
                    Application.Current?.FindResource("TxtNoCustomVersions") as string
                    ?? "No custom versions imported."));
                return;
            }

            foreach (var ver in filtered)
                content.Children.Add(CreateVersionCard(ver, CacheKind.OptiScaler, sizeBytes: GetDirectorySizeBytes(_componentService.GetOptiScalerCachePath(ver))));
        }

        private void RenderOptiPatcher(StackPanel content)
        {
            var versions = _componentService.GetDownloadedOptiPatcherVersions();
            var sizes = versions.ToDictionary(v => v, v => GetDirectorySizeBytes(_componentService.GetOptiPatcherCachePath(v)));
            content.Children.Add(CreateTotalSizeBadge(sizes.Values.Sum()));

            if (versions.Count == 0)
            {
                content.Children.Add(MakeEmptyLabel(Resource("TxtCacheNoVersionsCached", "No versions cached.")));
                return;
            }

            foreach (var ver in versions)
                content.Children.Add(CreateVersionCard(ver, CacheKind.OptiPatcher, sizeBytes: sizes[ver]));
        }


        private void RenderFsr4WithTabs(StackPanel content)
        {
            // Total across both variants and both sources (Mirror + Custom, INT8 + FP8 combined) —
            // switching tabs shouldn't make the number on top jump around.
            var fsr4TotalBytes = _componentService.GetDownloadedExtrasVersions()
                .Sum(v => GetDirectorySizeBytes(_componentService.GetExtrasDllCachePath(v)));
            content.Children.Add(CreateTotalSizeBadge(fsr4TotalBytes));

            // ── Tab bar row 1: Mirror | Custom ───────────────────────────────
            var sourceTabGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,*"),
                Margin = new Thickness(0, 0, 0, 8)
            };

            var sourceTabs = new[] { "fsr4-mirror", "fsr4-custom" };
            var sourceLabels = new[]
            {
                Application.Current?.FindResource("TxtTabMirror") as string ?? "Mirror",
                Application.Current?.FindResource("TxtTabCustom") as string ?? "Custom"
            };

            for (int i = 0; i < sourceTabs.Length; i++)
            {
                int idx = i;
                var btn = new Button
                {
                    Content = sourceLabels[idx],
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    FontSize = 11,
                    Padding = new Thickness(8, 5),
                    Margin = new Thickness(idx == 0 ? 0 : 2, 0, idx == sourceTabs.Length - 1 ? 0 : 2, 0)
                };
                btn.Classes.Add(_currentFsr4Tab == sourceTabs[idx] ? "BtnPrimary" : "BtnSecondary");
                btn.Click += (s, e) =>
                {
                    _currentFsr4Tab = sourceTabs[idx];
                    ShowSection("fsr4");
                };
                Grid.SetColumn(btn, i);
                sourceTabGrid.Children.Add(btn);
            }
            content.Children.Add(sourceTabGrid);

            // ── Tab bar row 2: INT8 | FP8 ────────────────────────────────────
            var variantTabGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,*"),
                Margin = new Thickness(0, 0, 0, 16)
            };

            var variantTabs = new[] { "fsr4-int8", "fsr4-fp8" };
            var variantLabels = new[] { "INT8", "FP8" };

            for (int i = 0; i < variantTabs.Length; i++)
            {
                int idx = i;
                var btn = new Button
                {
                    Content = variantLabels[idx],
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    FontSize = 11,
                    Padding = new Thickness(8, 5),
                    Margin = new Thickness(idx == 0 ? 0 : 2, 0, idx == variantTabs.Length - 1 ? 0 : 2, 0)
                };
                btn.Classes.Add(_currentFsr4Variant == variantTabs[idx] ? "BtnPrimary" : "BtnSecondary");
                btn.Click += (s, e) =>
                {
                    _currentFsr4Variant = variantTabs[idx];
                    ShowSection("fsr4");
                };
                Grid.SetColumn(btn, i);
                variantTabGrid.Children.Add(btn);
            }
            content.Children.Add(variantTabGrid);

            // ── Custom-only controls ──────────────────────────────────────────
            if (_currentFsr4Tab == "fsr4-custom")
            {
                // Add DLL button row
                var importRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 12) };
                var btnImport = new Button
                {
                    Name = "BtnImportCustomExtras",
                    Content = Application.Current?.FindResource("TxtAddDll") as string ?? "Add DLL",
                    Padding = new Thickness(12, 5),
                    FontSize = 11
                };
                btnImport.Classes.Add("BtnBase");
                btnImport.Click += BtnImportCustomExtras_Click;

                importRow.Children.Add(btnImport);
                Grid.SetColumn(btnImport, 1);
                content.Children.Add(importRow);

                // Info banner
                content.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#1A42A5F5")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#42A5F5")),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 8),
                    Margin = new Thickness(0, 0, 0, 12),
                    Child = new TextBlock
                    {
                        Text = Application.Current?.FindResource("TxtAddFsr4DllDesc") as string
                            ?? "Add a .zip/.7z/.rar package (or a single .dll) and select whether it contains an INT8 or FP8 FSR 4 model.",
                        Foreground = new SolidColorBrush(Color.Parse("#42A5F5")),
                        FontSize = 11,
                        TextWrapping = TextWrapping.Wrap
                    }
                });
            }

            // ── Version list ──────────────────────────────────────────────────
            var targetVariant = _currentFsr4Variant == "fsr4-fp8" ? Fsr4DllVariant.Fp8 : Fsr4DllVariant.Int8;
            var customSet = _componentService.CustomExtrasVersions;
            var allVersions = _componentService.GetDownloadedExtrasVersions();

            List<string> filtered;
            string emptyKey;
            if (_currentFsr4Tab == "fsr4-mirror")
            {
                filtered = allVersions
                    .Where(v => !customSet.Contains(v) && _componentService.GetExtrasDllVariant(v) == targetVariant)
                    .ToList();
                emptyKey = targetVariant == Fsr4DllVariant.Int8 ? "TxtFsr4NoMirrorInt8" : "TxtFsr4NoMirrorFp8";
            }
            else
            {
                filtered = allVersions
                    .Where(v => customSet.Contains(v) && _componentService.GetExtrasDllVariant(v) == targetVariant)
                    .ToList();
                emptyKey = targetVariant == Fsr4DllVariant.Int8 ? "TxtFsr4NoCustomInt8" : "TxtFsr4NoCustomFp8";
            }

            if (filtered.Count == 0)
            {
                var fallbackMap = new System.Collections.Generic.Dictionary<string, string>
                {
                    ["TxtFsr4NoMirrorInt8"] = "No INT8 mirror versions cached.",
                    ["TxtFsr4NoMirrorFp8"] = "No FP8 mirror versions cached.",
                    ["TxtFsr4NoCustomInt8"] = "No custom INT8 versions imported.",
                    ["TxtFsr4NoCustomFp8"] = "No custom FP8 versions imported."
                };
                content.Children.Add(MakeEmptyLabel(
                    Application.Current?.FindResource(emptyKey) as string ?? fallbackMap[emptyKey]));
                return;
            }

            foreach (var ver in filtered)
                content.Children.Add(CreateVersionCard(ver, CacheKind.Extras, sizeBytes: GetDirectorySizeBytes(_componentService.GetExtrasDllCachePath(ver))));
        }


        private void RenderFakenvapi(StackPanel content)
        {
            var downloadedVersions = _componentService.GetDownloadedFakenvapiVersions();
            var sizes = downloadedVersions.ToDictionary(v => v, v => GetDirectorySizeBytes(_componentService.GetFakenvapiCachePath(v)));
            content.Children.Add(CreateTotalSizeBadge(sizes.Values.Sum()));

            if (downloadedVersions.Count == 0)
            {
                content.Children.Add(MakeEmptyLabel(Resource("TxtCacheNoFakenvapiVersions", "No Fakenvapi versions cached.")));
                return;
            }

            foreach (var ver in downloadedVersions)
                content.Children.Add(CreateVersionCard(ver, CacheKind.Fakenvapi, sizeBytes: sizes[ver]));
        }

        private void RenderNukemfg(StackPanel content)
        {
            var nukemSizes = _componentService.GetDownloadedNukemFGVersions()
                .ToDictionary(v => v, v => GetDirectorySizeBytes(_componentService.GetNukemFGCachePath(v)));
            content.Children.Add(CreateTotalSizeBadge(nukemSizes.Values.Sum()));

            // Import archive button row
            var importRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 16) };
            var btnImport = new Button
            {
                Name = "BtnImportNukemFG",
                Content = Application.Current?.FindResource("TxtImportArchive") as string ?? "Import Archive",
                Padding = new Thickness(12, 5),
                FontSize = 11
            };
            btnImport.Classes.Add("BtnBase");
            btnImport.Click += BtnImportNukemFG_Click;

            importRow.Children.Add(btnImport);
            Grid.SetColumn(btnImport, 1);
            content.Children.Add(importRow);

            // Info banner
            content.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse("#1A42A5F5")),
                BorderBrush = new SolidColorBrush(Color.Parse("#42A5F5")),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 8),
                Margin = new Thickness(0, 0, 0, 12),
                Child = new TextBlock
                {
                    Text = Resource("TxtCacheNukemFGImportInfo",
                        "NukemFG versions are imported from .zip archives containing dlssg_to_fsr3_amd_is_better.dll."),
                    Foreground = new SolidColorBrush(Color.Parse("#42A5F5")),
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap
                }
            });

            // Version list
            if (nukemSizes.Count == 0)
            {
                content.Children.Add(MakeEmptyLabel(Resource("TxtCacheNoNukemFGVersions", "No NukemFG versions cached.")));
            }
            else
            {
                foreach (var ver in nukemSizes.Keys)
                    content.Children.Add(CreateVersionCard(ver, CacheKind.NukemFG, sizeBytes: nukemSizes[ver]));
            }
        }

        private void RenderHelixSR(StackPanel content)
        {
            var helixSizes = _componentService.GetDownloadedHelixSRVersions()
                .ToDictionary(v => v, v => GetDirectorySizeBytes(_componentService.GetHelixSRCachePath(v)));
            content.Children.Add(CreateTotalSizeBadge(helixSizes.Values.Sum()));

            if (helixSizes.Count == 0)
            {
                content.Children.Add(MakeEmptyLabel(Application.Current?.FindResource("TxtNoHelixSRVersions") as string ?? "No HelixSR versions cached."));
            }
            else
            {
                foreach (var ver in helixSizes.Keys)
                    content.Children.Add(CreateVersionCard(ver, CacheKind.HelixSR, sizeBytes: helixSizes[ver]));
            }
        }

        /// <summary>
        /// danielblnc/DLSS-NR-on-AMD downloads, part of "Setup NR". Versions land here automatically
        /// (Setup NR's Save button backgrounds the download — see DlssNrOnAmdService), but this tab
        /// also lets the user fetch an extra version ahead of time or free up space. On Linux, also
        /// lists guentra/DLSS-NR-on-AMD-Linux's cached tar.gz downloads underneath a divider — that
        /// fork is what Setup NR actually runs there instead of danielblnc's own installer (see
        /// ManageGameWindow.ExecuteLinuxWrapperInstallAsync) — rather than giving it a separate page.
        /// </summary>
        private void RenderDlssNrOnAmd(StackPanel content)
        {
            // No manual version picker here — versions land automatically (Setup NR's Save button
            // backgrounds the download, see DlssNrOnAmdService); this page is list + delete only.
            var versions = _dlssNrService.GetDownloadedVersions();
            var sizes = versions.ToDictionary(v => v, v => GetDirectorySizeBytes(_dlssNrService.GetCachePath(v)));

            var isLinux = !_platform.IsWindows();
            var linuxVersions = isLinux ? _dlssNrLinuxWrapperService.GetDownloadedVersions() : new List<string>();
            var linuxSizes = linuxVersions.ToDictionary(v => v, v => GetDirectorySizeBytes(_dlssNrLinuxWrapperService.GetCachePath(v)));
            // AMD-NR-bridge ("Mod + OptiScaler") downloads — deleting one is harmless: installs
            // download it again, and uninstalling doesn't need it.
            var bridgeVersions = _amdNrBridgeService.GetDownloadedVersions();
            var bridgeSizes = bridgeVersions.ToDictionary(v => v, v => GetDirectorySizeBytes(_amdNrBridgeService.GetCachePath(v)));

            content.Children.Add(CreateTotalSizeBadge(sizes.Values.Sum() + linuxSizes.Values.Sum() + bridgeSizes.Values.Sum()));

            if (bridgeVersions.Count > 0)
            {
                content.Children.Add(MakeSectionDivider(Resource("TxtCacheSectionAmdNrBridge", "GoldenNights/AMD-NR-bridge")));
                foreach (var ver in bridgeVersions)
                    content.Children.Add(CreateVersionCard(ver, CacheKind.AmdNrBridge, sizeBytes: bridgeSizes[ver]));
                if (versions.Count > 0 || linuxVersions.Count > 0)
                    content.Children.Add(MakeSectionDivider(Resource("TxtCacheSectionDlssNr", "danielblnc/DLSS-NR-on-AMD")));
            }

            if (versions.Count == 0 && linuxVersions.Count == 0)
            {
                content.Children.Add(MakeEmptyLabel(Resource("TxtCacheNoDlssNrVersions", "No danielblnc/DLSS-NR-on-AMD versions cached.")));
                return;
            }

            if (isLinux && bridgeVersions.Count == 0) content.Children.Add(MakeSectionDivider(Resource("TxtCacheSectionDlssNr", "danielblnc/DLSS-NR-on-AMD")));
            if (versions.Count == 0 && isLinux)
                content.Children.Add(MakeEmptyLabel(Resource("TxtCacheNoDlssNrVersions", "No danielblnc/DLSS-NR-on-AMD versions cached.")));
            foreach (var ver in versions)
                content.Children.Add(CreateVersionCard(ver, CacheKind.DlssNrOnAmd, sizeBytes: sizes[ver]));

            if (isLinux)
            {
                content.Children.Add(MakeSectionDivider(
                    Application.Current?.FindResource("TxtSetupNrLinuxWrapperCacheSection") as string ?? "Linux Fork (bulacha3)"));
                if (linuxVersions.Count == 0)
                    content.Children.Add(MakeEmptyLabel(Resource("TxtCacheNoDlssNrLinuxVersions",
                        "No bulacha3/DLSS-NR-on-AMD-Linux versions cached.")));
                foreach (var ver in linuxVersions)
                    content.Children.Add(CreateVersionCard(ver, CacheKind.DlssNrLinuxWrapper, sizeBytes: linuxSizes[ver]));
            }
        }

        /// <summary>
        /// Dedicated page (experimental, opt-in) for the one-time nvngx_dlssnr.dll cache Setup NR
        /// needs (see DlssNrOnAmdService) — unlike every other section here, this manages exactly one
        /// file rather than a list of versions: add it if missing, replace it with a newer copy, or
        /// remove it outright. The version shown comes straight from the cached file's own metadata
        /// (FileVersionInfo), matching what danielblnc's installer itself reports when it recognises
        /// the file (e.g. "recognised: nvngx_dlssnr.dll 310.8.0.0 (...)").
        /// </summary>
        private void RenderNvngxDlssNr(StackPanel content)
        {
            var txtTotalSize = CreateTotalSizeBadge(0);
            content.Children.Add(txtTotalSize);

            void UpdateTotalSize()
            {
                long total = 0;
                if (_dlssNrService.IsNvngxDlssNrCached())
                    total += SafeFileLength(_dlssNrService.CachedNvngxDlssNrPath);
                if (_dlssNrService.IsModeBOutputCached())
                    total += _dlssNrService.GetModeBOutputCacheSize();
                SetTotalSizeBadgeText(txtTotalSize, total);
            }

            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto"), VerticalAlignment = VerticalAlignment.Center };

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new TextBlock
            {
                Text = "nvngx_dlssnr.dll",
                FontWeight = FontWeight.Bold,
                Foreground = this.FindResource("BrTextPrimary") as IBrush ?? Brushes.White
            });
            var txtSubtitle = new TextBlock
            {
                FontSize = 12,
                Foreground = this.FindResource("BrTextSecondary") as IBrush,
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            stack.Children.Add(txtSubtitle);
            grid.Children.Add(stack);
            Grid.SetColumn(stack, 0);

            var btnAddUpdate = new Button { Padding = new Thickness(12, 4), FontSize = 11, Margin = new Thickness(8, 0, 0, 0) };
            btnAddUpdate.Classes.Add("BtnBase");
            grid.Children.Add(btnAddUpdate);
            Grid.SetColumn(btnAddUpdate, 1);

            var badgeSize = CreateSizeBadge(0);
            grid.Children.Add(badgeSize);
            Grid.SetColumn(badgeSize, 2);

            var btnDelete = new Button
            {
                Content = Application.Current?.FindResource("TxtDeletePlain") as string ?? "Delete",
                Padding = new Thickness(12, 4),
                FontSize = 11,
                Margin = new Thickness(8, 0, 0, 0)
            };
            btnDelete.Classes.Add("BtnSecondary");
            grid.Children.Add(btnDelete);
            Grid.SetColumn(btnDelete, 3);

            var card = new Border
            {
                Background = this.FindResource("BrBgCard") as IBrush ?? Brushes.Transparent,
                BorderBrush = this.FindResource("BrBorderSubtle") as IBrush ?? Brushes.DimGray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 12),
                Child = grid
            };
            content.Children.Add(card);

            void Refresh()
            {
                var cached = _dlssNrService.IsNvngxDlssNrCached();
                txtSubtitle.Text = cached
                    ? string.Format(Application.Current?.FindResource("TxtSetupNrNvngxVersionFormat") as string ?? "Version {0}",
                        _dlssNrService.GetCachedNvngxVersion() ?? "?")
                    : Application.Current?.FindResource("TxtSetupNrNvngxMissingStatus") as string ?? "nvngx_dlssnr.dll hasn't been added yet.";
                btnAddUpdate.Content = cached
                    ? Application.Current?.FindResource("TxtSetupNrUpdateNvngxBtn") as string ?? "Update nvngx_dlssnr.dll..."
                    : Application.Current?.FindResource("TxtSetupNrPickNvngxBtn") as string ?? "Select nvngx_dlssnr.dll...";
                btnDelete.IsVisible = cached;
                badgeSize.IsVisible = cached;
                if (cached) SetSizeBadgeText(badgeSize, SafeFileLength(_dlssNrService.CachedNvngxDlssNrPath));
                UpdateTotalSize();
            }
            Refresh();

            btnAddUpdate.Click += async (s, e) =>
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = Application.Current?.FindResource("TxtSetupNrPickNvngxTitle") as string ?? "Select nvngx_dlssnr.dll",
                    AllowMultiple = false,
                    FileTypeFilter = new[] { new FilePickerFileType("nvngx_dlssnr.dll") { Patterns = new[] { "nvngx_dlssnr.dll", "*.dll" } } }
                });
                if (files.Count == 0) return;

                var path = files[0].Path.IsAbsoluteUri ? files[0].Path.LocalPath : files[0].TryGetLocalPath();
                if (string.IsNullOrEmpty(path)) return;

                try
                {
                    _dlssNrService.ImportNvngxDlssNr(path);
                    Refresh();
                }
                catch (Exception ex)
                {
                    var errorFmt = Application.Current?.FindResource("TxtSetupNrCacheNvngxError") as string ?? "Could not cache the file: {0}";
                    await new ConfirmDialog(this, Resource("TxtError", "Error"), UserErrorFormatter.Format(errorFmt, ex)).ShowDialog<object>(this);
                }
            };

            btnDelete.Click += async (s, e) =>
            {
                var confirmed = await new ConfirmDialog(this,
                    Application.Current?.FindResource("TxtSetupNrDeleteNvngxTitle") as string ?? "Delete nvngx_dlssnr.dll",
                    Application.Current?.FindResource("TxtSetupNrDeleteNvngxMsg") as string ?? "Are you sure you want to delete the cached nvngx_dlssnr.dll? Games that already installed the mod keep their own copy.",
                    false
                ).ShowDialog<bool>(this);
                if (!confirmed) return;

                _dlssNrService.DeleteCachedNvngx();
                Refresh();
            };

            // Mode B ("Mod + OptiScaler") weights cache — see DlssNrOnAmdService's Mode B output cache
            // notes. Only shown once something is actually cached: there's nothing else to do here,
            // it's generated automatically on the first "Mod + OptiScaler" install, never picked by hand.
            var weightsGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), VerticalAlignment = VerticalAlignment.Center };
            var weightsStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            weightsStack.Children.Add(new TextBlock
            {
                Text = Application.Current?.FindResource("TxtSetupNrWeightsPageLbl") as string ?? "Neural Rendering Mod Weights",
                FontWeight = FontWeight.Bold,
                Foreground = this.FindResource("BrTextPrimary") as IBrush ?? Brushes.White
            });
            var txtWeightsSubtitle = new TextBlock
            {
                FontSize = 12,
                Foreground = this.FindResource("BrTextSecondary") as IBrush,
                Margin = new Thickness(0, 2, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            weightsStack.Children.Add(txtWeightsSubtitle);
            weightsGrid.Children.Add(weightsStack);
            Grid.SetColumn(weightsStack, 0);

            var badgeWeightsSize = CreateSizeBadge(0);
            weightsGrid.Children.Add(badgeWeightsSize);
            Grid.SetColumn(badgeWeightsSize, 1);

            var btnDeleteWeights = new Button
            {
                Content = Application.Current?.FindResource("TxtDeletePlain") as string ?? "Delete",
                Padding = new Thickness(12, 4),
                FontSize = 11,
                Margin = new Thickness(8, 0, 0, 0)
            };
            btnDeleteWeights.Classes.Add("BtnSecondary");
            weightsGrid.Children.Add(btnDeleteWeights);
            Grid.SetColumn(btnDeleteWeights, 2);

            var weightsCard = new Border
            {
                Background = this.FindResource("BrBgCard") as IBrush ?? Brushes.Transparent,
                BorderBrush = this.FindResource("BrBorderSubtle") as IBrush ?? Brushes.DimGray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 12),
                Margin = new Thickness(0, 8, 0, 0),
                Child = weightsGrid
            };
            content.Children.Add(weightsCard);

            void RefreshWeightsCard()
            {
                var cached = _dlssNrService.IsModeBOutputCached();
                weightsCard.IsVisible = cached;
                if (!cached) { UpdateTotalSize(); return; }

                var sizeBytes = _dlssNrService.GetModeBOutputCacheSize();
                var sizeMb = (int)Math.Round(sizeBytes / 1024.0 / 1024.0);
                txtWeightsSubtitle.Text = string.Format(
                    Application.Current?.FindResource("TxtSetupNrWeightsCachedStatus") as string ?? "Cached ({0} MB) — future \"Mod + OptiScaler\" installs skip danielblnc's installer.",
                    sizeMb);
                SetSizeBadgeText(badgeWeightsSize, sizeBytes);
                UpdateTotalSize();
            }
            RefreshWeightsCard();

            btnDeleteWeights.Click += async (s, e) =>
            {
                var confirmed = await new ConfirmDialog(this,
                    Application.Current?.FindResource("TxtSetupNrDeleteWeightsTitle") as string ?? "Delete cached weights",
                    Application.Current?.FindResource("TxtSetupNrDeleteWeightsMsg") as string ?? "Are you sure you want to delete the cached weights? The next \"Mod + OptiScaler\" install (on any game) will run danielblnc's installer again to regenerate them.",
                    false
                ).ShowDialog<bool>(this);
                if (!confirmed) return;

                _dlssNrService.DeleteModeBOutputCache();
                RefreshWeightsCard();
            };
        }

        /// <summary>
        /// Unlike every other section here, this isn't a list of versions of one component — it's a
        /// list of RenoDX addons, one per game (see ComponentManagementService.GetRenodxCachePath).
        /// Search box + Add button up top, filtered list below. The search box is built once and
        /// only the list panel gets rebuilt on each keystroke (via RefreshRenodxList), so typing
        /// doesn't lose focus the way re-running ShowSection() for the whole tab would.
        /// </summary>
        private void RenderRenodx(StackPanel content)
        {
            var allEntries = _componentService.GetAllCachedRenodxEntries();
            var totalBytes = allEntries.Sum(e => GetDirectorySizeBytes(_componentService.GetRenodxCachePath(e.GameKey)));
            content.Children.Add(CreateTotalSizeBadge(totalBytes));

            var topRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 12) };
            var txtSearch = new TextBox
            {
                Watermark = Application.Current?.FindResource("TxtRenodxSearchPlaceholder") as string ?? "Search by game…",
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetColumn(txtSearch, 0);
            var btnAdd = new Button
            {
                Content = Application.Current?.FindResource("TxtAdd") as string ?? "Add",
                Padding = new Thickness(12, 5),
                FontSize = 11
            };
            btnAdd.Classes.Add("BtnBase");
            Grid.SetColumn(btnAdd, 1);
            topRow.Children.Add(txtSearch);
            topRow.Children.Add(btnAdd);
            content.Children.Add(topRow);

            var listPanel = new StackPanel { Spacing = 8 };
            content.Children.Add(listPanel);

            void RefreshRenodxList()
            {
                listPanel.Children.Clear();
                var filter = txtSearch.Text ?? "";
                var entries = _componentService.GetAllCachedRenodxEntries()
                    .Where(e => filter.Length == 0 || e.DisplayName.Contains(filter, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(e => e.DisplayName, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (entries.Count == 0)
                {
                    listPanel.Children.Add(MakeEmptyLabel(
                        Application.Current?.FindResource("TxtNoRenodxCached") as string ?? "No RenoDX addons added yet."));
                    return;
                }

                foreach (var entry in entries)
                    listPanel.Children.Add(CreateRenodxCard(entry));
            }

            txtSearch.TextChanged += (s, e) => RefreshRenodxList();
            btnAdd.Click += async (s, e) =>
            {
                try
                {
                    var addDialog = new AddRenodxAddonWindow(this);
                    if (await addDialog.ShowDialog<bool>(this) != true ||
                        string.IsNullOrEmpty(addDialog.SelectedFilePath) || string.IsNullOrEmpty(addDialog.GameName))
                        return;

                    var overlay = this.FindControl<Grid>("OverlayImporting");
                    if (overlay != null) overlay.IsVisible = true;

                    await _componentService.ImportRenodxAddonAsync(addDialog.SelectedFilePath, addDialog.GameName, addDialog.GameName);

                    if (overlay != null) overlay.IsVisible = false;
                    RefreshRenodxList();
                    UpdateCacheInfo();
                }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[Cache] Add RenoDX addon failed: {ex}");
                    var overlay = this.FindControl<Grid>("OverlayImporting");
                    if (overlay != null) overlay.IsVisible = false;
                    await new ConfirmDialog(this, Resource("TxtImportError", "Import Error"),
                        UserErrorFormatter.Format(Resource("TxtCacheImportRenodxErrorFormat", "Failed to add RenoDX addon:\n{0}"), ex))
                        .ShowDialog<object>(this);
                }
            };

            RefreshRenodxList();
        }

        private Border CreateRenodxCard(RenodxCacheEntry entry)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*, Auto, Auto"), VerticalAlignment = VerticalAlignment.Center };

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(new TextBlock
            {
                Text = entry.DisplayName,
                FontWeight = FontWeight.Bold,
                Foreground = this.FindResource("BrTextPrimary") as IBrush ?? Brushes.White
            });
            stack.Children.Add(new TextBlock
            {
                Text = entry.FileName,
                FontSize = 11,
                Foreground = this.FindResource("BrTextSecondary") as IBrush ?? Brushes.Gray
            });
            grid.Children.Add(stack);
            Grid.SetColumn(stack, 0);

            var badgeSize = CreateSizeBadge(GetDirectorySizeBytes(_componentService.GetRenodxCachePath(entry.GameKey)));
            grid.Children.Add(badgeSize);
            Grid.SetColumn(badgeSize, 1);

            var btnDelete = new Button
            {
                Content = Application.Current?.FindResource("TxtDeletePlain") as string ?? "Delete",
                Padding = new Thickness(12, 4),
                FontSize = 11,
                Margin = new Thickness(8, 0, 0, 0),
                Tag = new VersionDeleteInfo { Version = entry.GameKey, Kind = CacheKind.Renodx }
            };
            btnDelete.Classes.Add("BtnSecondary");
            btnDelete.Click += BtnDelete_Click;
            grid.Children.Add(btnDelete);
            Grid.SetColumn(btnDelete, 2);

            return new Border
            {
                Background = this.FindResource("BrBgCard") as IBrush ?? Brushes.Transparent,
                BorderBrush = this.FindResource("BrBorderSubtle") as IBrush ?? Brushes.DimGray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 10),
                Child = grid
            };
        }

        private void RenderDlssEnablerWithTabs(StackPanel content)
        {
            // Total across both sources (Mirror + Custom combined) — switching tabs shouldn't make
            // the number on top jump around.
            var dlssTotalBytes = _componentService.GetDownloadedDlssEnablerMirrorVersions()
                    .Sum(v => GetDirectorySizeBytes(_componentService.GetDlssEnablerMirrorCachePath(v)))
                + _componentService.GetDownloadedDlssEnablerVersions()
                    .Sum(v => GetDirectorySizeBytes(_componentService.GetDlssEnablerCachePath(v)));
            content.Children.Add(CreateTotalSizeBadge(dlssTotalBytes));

            // ── Tab bar: Mirror | Custom ──────────────────────────────────────
            var tabGrid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,*"),
                Margin = new Thickness(0, 0, 0, 16)
            };

            var tabs = new[] { "dlss-mirror", "dlss-custom" };
            var labels = new[]
            {
                Application.Current?.FindResource("TxtTabMirror") as string ?? "Mirror",
                Application.Current?.FindResource("TxtTabCustom") as string ?? "Custom"
            };

            for (int i = 0; i < tabs.Length; i++)
            {
                int idx = i;
                var btn = new Button
                {
                    Content = labels[idx],
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    FontSize = 11,
                    Padding = new Thickness(8, 5),
                    Margin = new Thickness(idx == 0 ? 0 : 2, 0, idx == tabs.Length - 1 ? 0 : 2, 0)
                };
                btn.Classes.Add(_currentDlssTab == tabs[idx] ? "BtnPrimary" : "BtnSecondary");
                btn.Click += (s, e) =>
                {
                    _currentDlssTab = tabs[idx];
                    ShowSection("dlss-enabler");
                };
                Grid.SetColumn(btn, i);
                tabGrid.Children.Add(btn);
            }
            content.Children.Add(tabGrid);

            // ── Tab content ───────────────────────────────────────────────────
            if (_currentDlssTab == "dlss-mirror")
            {
                var mirrorVersions = _componentService.GetDownloadedDlssEnablerMirrorVersions();
                if (mirrorVersions.Count == 0)
                {
                    content.Children.Add(MakeEmptyLabel(
                        Application.Current?.FindResource("TxtDlssEnablerNoMirrorVersions") as string
                        ?? "No DLSS Enabler mirror versions cached."));
                }
                else
                {
                    foreach (var ver in mirrorVersions)
                        content.Children.Add(CreateVersionCard(ver, CacheKind.DlssEnablerMirror, sizeBytes: GetDirectorySizeBytes(_componentService.GetDlssEnablerMirrorCachePath(ver))));
                }
            }
            else
            {
                // ── Custom: Import button + info banner + list ────────────────
                var importRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 0, 0, 12) };
                var btnImport = new Button
                {
                    Name = "BtnImportDlssEnabler",
                    Content = Application.Current?.FindResource("TxtImportArchive") as string ?? "Import Archive",
                    Padding = new Thickness(12, 5),
                    FontSize = 11
                };
                btnImport.Classes.Add("BtnBase");
                btnImport.Click += BtnImportDlssEnabler_Click;

                importRow.Children.Add(btnImport);
                Grid.SetColumn(btnImport, 1);
                content.Children.Add(importRow);

                content.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#1A42A5F5")),
                    BorderBrush = new SolidColorBrush(Color.Parse("#42A5F5")),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(10, 8),
                    Margin = new Thickness(0, 0, 0, 12),
                    Child = new TextBlock
                    {
                        Text = Application.Current?.FindResource("TxtDlssEnablerImportBanner") as string ??
                            "DLSS Enabler versions are imported from a .dll file or a .zip/.7z/.rar archive containing version.dll or dlss-enabler-headless.dll.",
                        Foreground = new SolidColorBrush(Color.Parse("#42A5F5")),
                        FontSize = 11,
                        TextWrapping = TextWrapping.Wrap
                    }
                });

                var versions = _componentService.GetDownloadedDlssEnablerVersions();
                if (versions.Count == 0)
                {
                    content.Children.Add(MakeEmptyLabel(
                        Application.Current?.FindResource("TxtNoDlssEnablerVersions") as string
                        ?? "No DLSS Enabler versions cached."));
                }
                else
                {
                    foreach (var ver in versions)
                        content.Children.Add(CreateVersionCard(ver, CacheKind.DlssEnabler, sizeBytes: GetDirectorySizeBytes(_componentService.GetDlssEnablerCachePath(ver))));
                }
            }
        }


        private void RenderStreamline(StackPanel content)
        {
            var versions = _componentService.GetDownloadedStreamlineVersions();
            var sizes = versions.ToDictionary(v => v, v => GetDirectorySizeBytes(_componentService.GetStreamlineCachePath(v)));
            content.Children.Add(CreateTotalSizeBadge(sizes.Values.Sum()));

            if (versions.Count == 0)
            {
                content.Children.Add(MakeEmptyLabel(Application.Current?.FindResource("TxtNoStreamlineVersions") as string ?? "No Streamline SDK versions cached."));
                return;
            }

            foreach (var ver in versions)
                content.Children.Add(CreateVersionCard(ver, CacheKind.Streamline, sizeBytes: sizes[ver]));
        }

        // ── Size helpers ─────────────────────────────────────────────────────

        private static long GetDirectorySizeBytes(string dir)
        {
            if (!Directory.Exists(dir)) return 0;
            try { return new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); }
            catch { return 0; }
        }

        private static long SafeFileLength(string path)
        {
            try { return File.Exists(path) ? new FileInfo(path).Length : 0; }
            catch { return 0; }
        }

        private static string FormatBytes(long bytes)
        {
            const double kb = 1024, mb = kb * 1024, gb = mb * 1024;
            return bytes switch
            {
                >= (long)gb => $"{bytes / gb:0.##} GB",
                >= (long)mb => $"{bytes / mb:0.#} MB",
                >= (long)kb => $"{bytes / kb:0} KB",
                _ => $"{bytes} B"
            };
        }

        private string FormatTotalSizeText(long totalBytes) => string.Format(
            Application.Current?.FindResource("TxtCacheTotalSizeFormat") as string ?? "Total size: {0}",
            FormatBytes(totalBytes));

        /// <summary>Compact pill shown at the top of each page with the summed size of everything it
        /// lists — call <see cref="SetTotalSizeBadgeText"/> to update it in place after the page's own
        /// items (and their sizes) are known.</summary>
        private Border CreateTotalSizeBadge(long totalBytes)
        {
            return new Border
            {
                Background = this.FindResource("BrBgElevated") as IBrush ?? Brushes.Transparent,
                BorderBrush = this.FindResource("BrBorderSubtle") as IBrush ?? Brushes.DimGray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(12, 4),
                Margin = new Thickness(0, 0, 0, 12),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock
                {
                    Text = FormatTotalSizeText(totalBytes),
                    FontSize = 12,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = this.FindResource("BrAccent") as IBrush ?? Brushes.DeepSkyBlue
                }
            };
        }

        private void SetTotalSizeBadgeText(Border badge, long totalBytes)
        {
            if (badge.Child is TextBlock tb) tb.Text = FormatTotalSizeText(totalBytes);
        }

        /// <summary>Small pill showing one item's own on-disk size, placed to the left of its Delete
        /// button. Update via <see cref="SetSizeBadgeText"/> if the item's card stays alive and the
        /// size can change without a full re-render.</summary>
        private Border CreateSizeBadge(long bytes)
        {
            return new Border
            {
                Background = this.FindResource("BrBgElevated") as IBrush ?? Brushes.Transparent,
                BorderBrush = this.FindResource("BrBorderSubtle") as IBrush ?? Brushes.DimGray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 3),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
                Child = new TextBlock
                {
                    Text = FormatBytes(bytes),
                    FontSize = 10,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = this.FindResource("BrTextSecondary") as IBrush ?? Brushes.Gray
                }
            };
        }

        private void SetSizeBadgeText(Border badge, long bytes)
        {
            if (badge.Child is TextBlock tb) tb.Text = FormatBytes(bytes);
        }

        // ── Version card ──────────────────────────────────────────────────────

        private Border CreateVersionCard(string version, CacheKind kind = CacheKind.OptiScaler, bool isDeletable = true, long? sizeBytes = null)
        {
            var isExtras = kind == CacheKind.Extras;
            var grid = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*, Auto, Auto"),
                VerticalAlignment = VerticalAlignment.Center
            };

            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            titleRow.Children.Add(new TextBlock
            {
                Text = isExtras ? _componentService.GetExtrasDllDisplayName(version) : version,
                FontWeight = FontWeight.Bold,
                Foreground = this.FindResource("BrTextPrimary") as IBrush ?? Brushes.White
            });
            if (isExtras)
                titleRow.Children.Add(CreateFsr4VariantBadge(_componentService.GetExtrasDllVariant(version)));
            stack.Children.Add(titleRow);

            grid.Children.Add(stack);
            Grid.SetColumn(stack, 0);

            if (sizeBytes.HasValue)
            {
                var badgeSize = CreateSizeBadge(sizeBytes.Value);
                grid.Children.Add(badgeSize);
                Grid.SetColumn(badgeSize, 1);
            }

            if (isDeletable)
            {
                var btnDelete = new Button
                {
                    Content = Application.Current?.FindResource("TxtDeletePlain") as string ?? "Delete",
                    Padding = new Thickness(12, 4),
                    FontSize = 11,
                    Margin = new Thickness(8, 0, 0, 0),
                    Tag = new VersionDeleteInfo { Version = version, Kind = kind }
                };
                btnDelete.Classes.Add("BtnSecondary");
                btnDelete.Click += BtnDelete_Click;
                grid.Children.Add(btnDelete);
                Grid.SetColumn(btnDelete, 2);
            }

            var border = new Border
            {
                Background = this.FindResource("BrBgCard") as IBrush ?? Brushes.Transparent,
                BorderBrush = this.FindResource("BrBorderSubtle") as IBrush ?? Brushes.DimGray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16, 10),
                Tag = version,
                Child = grid
            };

            return border;
        }

        private static Border CreateFsr4VariantBadge(Fsr4DllVariant variant) => new()
        {
            CornerRadius = new CornerRadius(4),
            Background = new SolidColorBrush(Color.Parse(variant == Fsr4DllVariant.Fp8 ? "#2563EB" : "#0EA5E9")),
            Padding = new Thickness(5, 1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = variant == Fsr4DllVariant.Fp8 ? "FP8" : "INT8",
                FontSize = 9,
                Foreground = Brushes.White,
                FontWeight = FontWeight.Bold,
                VerticalAlignment = VerticalAlignment.Center
            }
        };


        private TextBlock MakeEmptyLabel(string text) => new TextBlock
        {
            Text = text,
            FontSize = 13,
            Foreground = this.FindResource("BrTextSecondary") as IBrush,
            Margin = new Thickness(0, 8, 0, 0)
        };

        /// <summary>Separates two groups of version cards within the same page (e.g. danielblnc's
        /// releases from guentra's fork releases in RenderDlssNrOnAmd) — a thin rule plus a caption
        /// label, rather than a whole separate sidebar page for what both amount to "Setup NR".</summary>
        private StackPanel MakeSectionDivider(string label)
        {
            var panel = new StackPanel { Margin = new Thickness(0, 16, 0, 8) };
            panel.Children.Add(new Border
            {
                Height = 1,
                Background = this.FindResource("BrBorderSubtle") as IBrush ?? Brushes.DimGray,
                Margin = new Thickness(0, 0, 0, 8)
            });
            panel.Children.Add(new TextBlock
            {
                Text = label,
                FontSize = 12,
                FontWeight = FontWeight.Bold,
                Foreground = this.FindResource("BrTextSecondary") as IBrush
            });
            return panel;
        }

        private void UpdateCacheInfo()
        {
            var txtCacheInfo = this.FindControl<TextBlock>("TxtCacheInfo");
            if (txtCacheInfo == null) return;

            var versions = _componentService.GetDownloadedOptiScalerVersions();
            var extras = _componentService.GetDownloadedExtrasVersions();
            var optiPatcher = _componentService.GetDownloadedOptiPatcherVersions();
            var nukemfg = _componentService.GetDownloadedNukemFGVersions();
            var fakenvapi = _componentService.GetDownloadedFakenvapiVersions();
            var dlssEnabler = _componentService.GetDownloadedDlssEnablerVersions();
            var streamline = _componentService.GetDownloadedStreamlineVersions();
            var renodx = _componentService.GetAllCachedRenodxEntries();
            var dlssNrOnAmd = _dlssNrService.GetDownloadedVersions();
            var amdNrBridge = _amdNrBridgeService.GetDownloadedVersions();
            var helixsr = _componentService.GetDownloadedHelixSRVersions();
            int total = versions.Count + extras.Count + optiPatcher.Count + nukemfg.Count + fakenvapi.Count + dlssEnabler.Count + streamline.Count + renodx.Count + dlssNrOnAmd.Count + amdNrBridge.Count + helixsr.Count;
            txtCacheInfo.Text = string.Format(Resource("TxtCacheItemsCachedFormat", "{0} items cached locally."), total);
        }

        // ── Delete ─────────────────────────────────────────────────────────────

        private enum CacheKind
        {
            OptiScaler, Extras, OptiPatcher, NukemFG, Fakenvapi, DlssEnabler,
            Streamline, DlssEnablerMirror, Renodx, DlssNrOnAmd, DlssNrLinuxWrapper, AmdNrBridge, HelixSR,
        }

        private sealed class VersionDeleteInfo
        {
            /// <summary>The version string for every component except RenoDX, where this instead
            /// carries the per-game GameKey (see ComponentManagementService.GetRenodxCachePath).</summary>
            public string Version { get; set; } = "";
            public CacheKind Kind { get; set; } = CacheKind.OptiScaler;
        }

        private async void BtnDelete_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                if (sender is not Button btn || btn.Tag is not VersionDeleteInfo info) return;

                var dialog = new ConfirmDialog(this, DeleteTitle(info), DeleteMessage(info), false);
                if (!await dialog.ShowDialog<bool>(this)) return;

                try
                {
                    DeleteCachedVersion(info);
                    ShowSection(_currentSection);
                    UpdateCacheInfo();
                }
                catch (Exception ex)
                {
                    await new ConfirmDialog(this, Resource("TxtError", "Error"),
                        UserErrorFormatter.Format(Resource("TxtCacheDeleteErrorFormat", "Failed to delete version: {0}"), ex))
                        .ShowDialog<object>(this);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnDelete_Click));
            }
        }

        private static string DeleteTitle(VersionDeleteInfo info) => info.Kind switch
        {
            CacheKind.Fakenvapi => Resource("TxtCacheDeleteFakenvapiTitle", "Delete Fakenvapi Version"),
            CacheKind.NukemFG => Resource("TxtCacheDeleteNukemFGTitle", "Delete NukemFG Version"),
            CacheKind.DlssEnablerMirror or CacheKind.DlssEnabler =>
                Application.Current?.FindResource("TxtDeleteDlssEnablerTitle") as string ?? "Delete DLSS Enabler Version",
            CacheKind.Streamline =>
                Application.Current?.FindResource("TxtDeleteStreamlineTitle") as string ?? "Delete Streamline Version",
            CacheKind.Extras => Resource("TxtCacheDeleteFsr4ExtraTitle", "Delete FSR4 Extra"),
            CacheKind.Renodx => Resource("TxtCacheDeleteRenodxTitle", "Delete RenoDX Addon"),
            CacheKind.DlssNrOnAmd => Resource("TxtCacheDeleteDlssNrTitle", "Delete danielblnc/DLSS-NR-on-AMD Version"),
            CacheKind.AmdNrBridge => Resource("TxtCacheDeleteAmdNrBridgeTitle", "Delete AMD-NR-bridge Version"),
            CacheKind.HelixSR =>
                Application.Current?.FindResource("TxtDeleteHelixSRTitle") as string ?? "Delete HelixSR Version",
            CacheKind.DlssNrLinuxWrapper => Resource("TxtCacheDeleteDlssNrLinuxTitle", "Delete bulacha3/DLSS-NR-on-AMD-Linux Version"),
            _ => Resource("TxtCacheDeleteOptiScalerTitle", "Delete OptiScaler Version"),
        };

        private static string DeleteMessage(VersionDeleteInfo info) => info.Kind switch
        {
            CacheKind.Fakenvapi => string.Format(
                Resource("TxtCacheDeleteFakenvapiMsgFormat", "Are you sure you want to delete Fakenvapi '{0}' from cache?"), info.Version),
            CacheKind.NukemFG => string.Format(
                Resource("TxtCacheDeleteNukemFGMsgFormat", "Are you sure you want to delete NukemFG '{0}' from cache?"), info.Version),
            CacheKind.DlssEnablerMirror or CacheKind.DlssEnabler => string.Format(
                Application.Current?.FindResource("TxtDeleteDlssEnablerMsgFormat") as string
                    ?? "Are you sure you want to delete DLSS Enabler '{0}' from cache?", info.Version),
            CacheKind.Streamline => string.Format(
                Application.Current?.FindResource("TxtDeleteStreamlineMsgFormat") as string
                    ?? "Are you sure you want to delete Streamline '{0}' from cache?", info.Version),
            CacheKind.Extras => string.Format(
                Resource("TxtCacheDeleteFsr4ExtraMsgFormat", "Are you sure you want to delete FSR 4 Swap Extra {0}?"), info.Version),
            CacheKind.Renodx => string.Format(
                Resource("TxtCacheDeleteRenodxMsgFormat", "Are you sure you want to delete the RenoDX addon for '{0}'?"), info.Version),
            CacheKind.DlssNrOnAmd => string.Format(
                Resource("TxtCacheDeleteDlssNrMsgFormat", "Are you sure you want to delete danielblnc's mod '{0}' from cache?"), info.Version),
            CacheKind.AmdNrBridge => string.Format(
                Resource("TxtCacheDeleteAmdNrBridgeMsgFormat", "Are you sure you want to delete AMD-NR-bridge '{0}' from cache?"), info.Version),
            CacheKind.HelixSR => string.Format(
                Application.Current?.FindResource("TxtDeleteHelixSRMsgFormat") as string
                    ?? "Are you sure you want to delete HelixSR '{0}' from cache?", info.Version),
            CacheKind.DlssNrLinuxWrapper => string.Format(
                Resource("TxtCacheDeleteDlssNrLinuxMsgFormat", "Are you sure you want to delete the Linux fork '{0}' from cache?"), info.Version),
            _ => string.Format(
                Resource("TxtCacheDeleteOptiScalerMsgFormat", "Are you sure you want to delete OptiScaler {0} from cache?"), info.Version),
        };

        private void DeleteCachedVersion(VersionDeleteInfo info)
        {
            switch (info.Kind)
            {
                case CacheKind.Fakenvapi: _componentService.DeleteFakenvapiCache(info.Version); break;
                case CacheKind.NukemFG: _componentService.DeleteNukemFGCache(info.Version); break;
                case CacheKind.DlssEnablerMirror: _componentService.DeleteDlssEnablerMirrorCache(info.Version); break;
                case CacheKind.DlssEnabler: _componentService.DeleteDlssEnablerCache(info.Version); break;
                case CacheKind.Streamline: _componentService.DeleteStreamlineCache(info.Version); break;
                case CacheKind.Extras: _componentService.DeleteExtrasCache(info.Version); break;
                case CacheKind.OptiPatcher: _componentService.DeleteOptiPatcherCache(info.Version); break;
                case CacheKind.Renodx: _componentService.DeleteRenodxCache(info.Version); break;
                case CacheKind.DlssNrOnAmd: _dlssNrService.DeleteCache(info.Version); break;
                case CacheKind.DlssNrLinuxWrapper: _dlssNrLinuxWrapperService.DeleteCache(info.Version); break;
                case CacheKind.AmdNrBridge: _amdNrBridgeService.DeleteCache(info.Version); break;
                case CacheKind.HelixSR: _componentService.DeleteHelixSRCache(info.Version); break;
                default: _componentService.DeleteOptiScalerCache(info.Version); break;
            }
        }

        // ── Import ─────────────────────────────────────────────────────────────

        private async void BtnImportCustom_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                    {
                        Title = Resource("TxtCachePickOptiArchiveTitle", "Select OptiScaler Archive"),
                        AllowMultiple = false,
                        FileTypeFilter = new[]
                        {
                            new FilePickerFileType(Resource("TxtCacheArchiveFilter7z", "Archives (7z, zip, rar)"))
                            {
                                Patterns = new[] { "*.7z", "*.zip", "*.rar" }
                            }
                        }
                    });

                    if (files == null || files.Count == 0) return;

                    var filePath = files[0].Path.IsAbsoluteUri
                        ? files[0].Path.LocalPath
                        : files[0].TryGetLocalPath();
                    if (string.IsNullOrEmpty(filePath)) return;

                    var overlay = this.FindControl<Grid>("OverlayImporting");
                    if (overlay != null) overlay.IsVisible = true;
                    if (sender is Button btnSender) btnSender.IsEnabled = false;

                    var versionName = await _componentService.ImportCustomOptiScalerVersionAsync(filePath);
                    DebugWindow.Log($"[Cache] Custom version imported: {versionName}");

                    if (overlay != null) overlay.IsVisible = false;
                    if (sender is Button btnSender2) btnSender2.IsEnabled = true;

                    _currentOptiTab = "opti-custom";
                    ShowSection("opti");
                    UpdateSidebarSelection("opti");
                    UpdateCacheInfo();
                }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[Cache] Import custom version failed: {ex}");
                    var overlay = this.FindControl<Grid>("OverlayImporting");
                    if (overlay != null) overlay.IsVisible = false;
                    if (sender is Button btnSender) btnSender.IsEnabled = true;
                    await new ConfirmDialog(this, Resource("TxtImportError", "Import Error"),
                        UserErrorFormatter.Format(Resource("TxtCacheImportCustomErrorFormat", "Failed to import custom version:\n{0}"), ex))
                        .ShowDialog<object>(this);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnImportCustom_Click));
            }
        }

        // ── Add FSR 4 DLL ─────────────────────────────────────────────────────

        private async void BtnImportCustomExtras_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var addDialog = new AddFsr4DllWindow(this);
                    if (await addDialog.ShowDialog<bool>(this) != true || string.IsNullOrEmpty(addDialog.SelectedFilePath)) return;

                    var overlay = this.FindControl<Grid>("OverlayImporting");
                    if (overlay != null) overlay.IsVisible = true;
                    if (sender is Button btnSender) btnSender.IsEnabled = false;

                    var versionName = await _componentService.ImportCustomExtrasArchiveAsync(addDialog.SelectedFilePath, addDialog.SelectedVariant);
                    DebugWindow.Log($"[Cache] Custom FSR 4 {addDialog.SelectedVariant} version imported: {versionName}");

                    if (overlay != null) overlay.IsVisible = false;
                    if (sender is Button btnSender2) btnSender2.IsEnabled = true;

                    _currentFsr4Tab = "fsr4-custom";
                    _currentFsr4Variant = addDialog.SelectedVariant == Fsr4DllVariant.Fp8 ? "fsr4-fp8" : "fsr4-int8";
                    ShowSection("fsr4");
                    UpdateSidebarSelection("fsr4");
                    UpdateCacheInfo();
                }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[Cache] Add FSR 4 DLL failed: {ex}");
                    var overlay = this.FindControl<Grid>("OverlayImporting");
                    if (overlay != null) overlay.IsVisible = false;
                    if (sender is Button btnSender) btnSender.IsEnabled = true;
                    await new ConfirmDialog(this, Resource("TxtImportError", "Import Error"),
                        UserErrorFormatter.Format(Resource("TxtCacheImportFsr4ErrorFormat", "Failed to add FSR 4 DLL package:\n{0}"), ex))
                        .ShowDialog<object>(this);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnImportCustomExtras_Click));
            }
        }

        // ── Import NukemFG ─────────────────────────────────────────────────

        private async void BtnImportNukemFG_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                    {
                        Title = Resource("TxtCachePickNukemFGArchiveTitle", "Select NukemFG Archive"),
                        AllowMultiple = false,
                        FileTypeFilter = new[]
                        {
                            new FilePickerFileType(Resource("TxtCacheArchiveFilterZip", "Archives (zip, 7z, rar)"))
                            {
                                Patterns = new[] { "*.zip", "*.7z", "*.rar" }
                            }
                        }
                    });

                    if (files == null || files.Count == 0) return;

                    var filePath = files[0].Path.IsAbsoluteUri
                        ? files[0].Path.LocalPath
                        : files[0].TryGetLocalPath();
                    if (string.IsNullOrEmpty(filePath)) return;

                    var overlay = this.FindControl<Grid>("OverlayImporting");
                    if (overlay != null) overlay.IsVisible = true;
                    if (sender is Button btnSender) btnSender.IsEnabled = false;

                    var versionName = await _componentService.ImportNukemFGArchiveAsync(filePath);
                    DebugWindow.Log($"[Cache] NukemFG version imported: {versionName}");

                    if (overlay != null) overlay.IsVisible = false;
                    if (sender is Button btnSender2) btnSender2.IsEnabled = true;

                    ShowSection("nukemfg");
                    UpdateSidebarSelection("nukemfg");
                    UpdateCacheInfo();
                }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[Cache] Import NukemFG failed: {ex}");
                    var overlay = this.FindControl<Grid>("OverlayImporting");
                    if (overlay != null) overlay.IsVisible = false;
                    if (sender is Button btnSender) btnSender.IsEnabled = true;
                    await new ConfirmDialog(this, Resource("TxtImportError", "Import Error"),
                        UserErrorFormatter.Format(Resource("TxtCacheImportNukemFGErrorFormat", "Failed to import NukemFG version:\n{0}"), ex))
                        .ShowDialog<object>(this);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnImportNukemFG_Click));
            }
        }

        // ── Import DLSS Enabler ──────────────────────────────────────────────

        private async void BtnImportDlssEnabler_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var addDialog = new AddDlssEnablerWindow(this);
                    if (await addDialog.ShowDialog<bool>(this) != true || string.IsNullOrEmpty(addDialog.SelectedFilePath) || string.IsNullOrEmpty(addDialog.SelectedName))
                        return;

                    var overlay = this.FindControl<Grid>("OverlayImporting");
                    if (overlay != null) overlay.IsVisible = true;
                    if (sender is Button btnSender) btnSender.IsEnabled = false;

                    var versionName = await _componentService.ImportDlssEnablerAsync(addDialog.SelectedFilePath, addDialog.SelectedName);
                    DebugWindow.Log($"[Cache] DLSS Enabler version imported: {versionName}");

                    if (overlay != null) overlay.IsVisible = false;
                    if (sender is Button btnSender2) btnSender2.IsEnabled = true;

                    _currentDlssTab = "dlss-custom";
                    ShowSection("dlss-enabler");
                    UpdateSidebarSelection("dlss-enabler");
                    UpdateCacheInfo();
                }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[Cache] Import DLSS Enabler failed: {ex}");
                    var overlay = this.FindControl<Grid>("OverlayImporting");
                    if (overlay != null) overlay.IsVisible = false;
                    if (sender is Button btnSender) btnSender.IsEnabled = true;
                    await new ConfirmDialog(this, Resource("TxtImportError", "Import Error"),
                        UserErrorFormatter.Format(Resource("TxtCacheImportDlssEnablerErrorFormat", "Failed to import DLSS Enabler version:\n{0}"), ex))
                        .ShowDialog<object>(this);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnImportDlssEnabler_Click));
            }
        }

        // ── Close ──────────────────────────────────────────────────────────────

        private void BtnClose_Click(object? sender, RoutedEventArgs e) => SafeFireAndForget.Run(() => CloseAnimated(), context: nameof(BtnClose_Click));

        private async Task CloseAnimated()
        {
            if (_isAnimatingClose) return;
            _isAnimatingClose = true;
            DialogDimHelper.HideDimNow(this);
            var rootPanel = this.FindControl<Panel>("RootPanel");
            if (rootPanel != null) rootPanel.Opacity = 0;
            await Task.Delay(220);
            this.Close();
        }
    }
}
