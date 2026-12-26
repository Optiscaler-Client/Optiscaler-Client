// Phase 3 presentation split: ManageGameWindow member group.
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
    public partial class ManageGameWindow
    {
        private async Task LoadVersionsAsync()
        {
            // A bare Setup NR *selection* that was never staged/installed shouldn't override the
            // Default Versions setting forever on reopen — unlike every other selector in this window
            // (OptiScaler version, profile, etc.), which only take effect once Install is actually
            // clicked, CmbSetupNr's handler writes PendingDlssNrOnAmdMode straight to Game the moment
            // an option is picked. Without this, closing the window right after merely picking
            // "danielblnc mod only" (never installing it) left it stuck selected on every future
            // reopen instead of resetting to reflect Settings like everything else does.
            // CleanupOrphanedDanielModStage (normally invoked later from UpdateStatus) handles a
            // genuinely staged-but-incomplete install differently — deletes the leftover files, then
            // clears Pending itself — so it's called here too, defensively, before this unconditionally
            // drops whatever Pending value remains: a real orphan still gets its files cleaned up
            // rather than just having the field silently nulled out from under it. Placed here (once,
            // synchronously, before the window has rendered or could have taken any input) rather than
            // in PopulateVersionSelectors, which this method calls twice — a stray call there could
            // otherwise race a selection the user only just made in this very session.
            CleanupOrphanedDanielModStage();
            if (!_game.IsDlssNrOnAmdInstalled)
            {
                _game.PendingDlssNrOnAmdMode = null;
                _game.PendingDlssNrOnAmdVersion = null;
            }

            var componentService = AppServices.Components;

            // Load profiles (purely local/disk — always fast)
            var profileService = AppServices.Profiles;
            var profiles = profileService.GetAllProfiles();
            var defaultProfileName = componentService.Config.DefaultProfileName;
            _defaultProfileName = !string.IsNullOrWhiteSpace(defaultProfileName)
                && profiles.Any(p => p.Name.Equals(defaultProfileName, StringComparison.OrdinalIgnoreCase))
                    ? defaultProfileName
                    : profileService.GetDefaultProfile().Name;

            // Default injection DLL: an explicit pin from Manage Default Versions wins outright and
            // is never overridden by the wiki's per-game suggestion (see _injectionMethodPinnedByConfig).
            // "Auto"/unset leaves the XAML's dxgi.dll default in place for that suggestion to resolve.
            var defaultInjectionMethod = componentService.Config.DefaultInjectionMethod;
            if (!string.IsNullOrEmpty(defaultInjectionMethod) && !defaultInjectionMethod.Equals("auto", StringComparison.OrdinalIgnoreCase))
            {
                var cmbInjection = this.FindControl<ComboBox>("CmbInjectionMethod");
                if (cmbInjection != null)
                {
                    for (int i = 0; i < cmbInjection.Items.Count; i++)
                    {
                        if ((cmbInjection.Items[i] as ComboBoxItem)?.Tag?.ToString() == defaultInjectionMethod)
                        {
                            cmbInjection.SelectedIndex = i;
                            _injectionMethodPinnedByConfig = true;
                            break;
                        }
                    }
                }
            }

            // Immediately populate ALL selectors from disk cache (no API wait).
            // This eliminates the ~1s "popup" delay when versions are already cached.
            PopulateProfileSelector(profileService, profiles, _lastSelectedProfileName ?? _defaultProfileName);
            PopulateSpoofingComboBox();
            PopulateVersionSelectors(componentService);

            // Wait for the GitHub API check (may block if startup check is in-flight,
            // which is intentional — the semaphore prevents concurrent fetches and ensures
            // we get fresh data before the second populate).
            // Always re-populate selectors afterwards, even if the check threw.
            try
            {
                await componentService.CheckForUpdatesAsync();
            }
            catch (GitHubRateLimitException) { /* rate limited — show whatever is cached */ }
            catch (Exception) { /* network error — show whatever is cached */ }
            finally
            {
                // Re-populate version selectors with updated data from API (or from cache if API was skipped/failed)
                PopulateVersionSelectors(componentService);
            }
        }

        /// <summary>
        /// Populates the OptiScaler version, Extras, and OptiPatcher combo boxes
        /// from whatever is currently in the ComponentManagementService's static cache.
        /// Safe to call multiple times — properly unregisters/re-registers event handlers.
        /// </summary>
        private void PopulateVersionSelectors(ComponentManagementService componentService)
        {
            _cachedComponentService = componentService;
            _betaVersions = componentService.BetaVersions;
            _nightlyVersions = componentService.NightlyVersions;
            _customVersions = componentService.CustomVersions;

            // Show/hide Custom tab based on whether custom versions exist
            var btnCustom = this.FindControl<Button>("BtnOptiCustom");
            var gridTabs = this.FindControl<Grid>("GridOptiTabs");
            bool hasCustom = _customVersions.Count > 0;
            if (btnCustom != null) btnCustom.IsVisible = hasCustom;
            if (gridTabs != null)
                gridTabs.ColumnDefinitions = hasCustom
                    ? new ColumnDefinitions("*,*,*,*")
                    : new ColumnDefinitions("*,*,*");

            // Determine initial tab only on the first load
            if (!_optiTabInitialized)
            {
                var configDefault = componentService.EffectiveDefaultOptiScalerVersion;
                _optiShowingBeta = !string.IsNullOrEmpty(configDefault) && _betaVersions.Contains(configDefault);
                _optiShowingNightly = !string.IsNullOrEmpty(configDefault) && _nightlyVersions.Contains(configDefault);
                _optiShowingCustom = !string.IsNullOrEmpty(configDefault) && _customVersions.Contains(configDefault);
                if (_optiShowingCustom || _optiShowingNightly) _optiShowingBeta = false;
                if (_optiShowingCustom) _optiShowingNightly = false;
                _optiTabInitialized = true;
            }

            UpdateOptiChannelButtons();
            PopulateOptiVersionCombo(componentService);

            // ── Populate FSR 4 Swap Extras selector ────────────────────────────
            PopulateExtrasComboBox(componentService);

            // ── Populate OptiPatcher selector ─────────────────────────────────
            PopulateOptiPatcherComboBox(componentService);

            // ── Populate NukemFG selector ─────────────────────────────────────
            PopulateNukemFGComboBox(componentService);

            // ── Populate Fakenvapi selector ───────────────────────────────────
            PopulateFakenvapiComboBox(componentService);

            // ── Populate HelixSR selector ─────────────────────────────────────
            PopulateHelixSRComboBox(componentService);

            // ── Populate RenoDX selector (experimental, opt-in) ───────────────
            var showExperimental = componentService.Config.ShowExperimentalFeatures;
            var experimentalZone = this.FindControl<Control>("BorderExperimentalZone");
            if (experimentalZone != null) experimentalZone.IsVisible = showExperimental;
            var experimentalChip = this.FindControl<Control>("BorderExperimentalChip");
            if (experimentalChip != null) experimentalChip.IsVisible = showExperimental;
            var gridExperimentalZone = this.FindControl<Grid>("GridExperimentalZone");
            if (gridExperimentalZone != null) gridExperimentalZone.IsVisible = showExperimental;
            if (showExperimental)
                PopulateRenodxComboBox(componentService);
            SafeFireAndForget.Run(() => PopulateDlssgSm86Async(componentService), context: nameof(PopulateVersionSelectors));

            // "Setup NR" — on Linux this runs guentra/DLSS-NR-on-AMD-Linux (an unofficial third-party
            // fork) instead of danielblnc's own installer directly, since the mod's HIP-based GPU
            // check can't pass under Wine (see ExecuteLinuxWrapperInstallAsync). Stays visible there
            // too (not Windows-only) — only the warning banner below is Linux-specific.
            var dlssNrPanel = this.FindControl<Control>("PanelDlssNrOnAmd");
            if (dlssNrPanel != null) dlssNrPanel.IsVisible = showExperimental;
            var dlssNrDanielPanel = this.FindControl<Control>("PanelDlssNrDanielVersion");
            if (dlssNrDanielPanel != null) dlssNrDanielPanel.IsVisible = showExperimental;
            // Actual visibility of PanelDlssNrLinuxWrapperWarning is driven by CmbSetupNr_SelectionChanged
            // (only for "daniel-only", on Linux) — not set here, since it lives in the shared
            // PanelFsr4SwapOnlyHint/PanelModdedWarning info-panel area rather than under this experimental zone.

            // On Linux, "Setup NR" runs via guentra/DLSS-NR-on-AMD-Linux, a fork of danielblnc's mod —
            // labeled explicitly so the combo item doesn't imply it's danielblnc's own installer.
            var cmbSetupNrLabel = this.FindControl<ComboBox>("CmbSetupNr");
            var danielOnlyItem = cmbSetupNrLabel?.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (i.Tag as string) == "daniel-only");
            if (danielOnlyItem != null)
            {
                danielOnlyItem.Content = _platform.IsWindows()
                    ? GetResourceString("TxtSetupNrModeDanielOnlyShort", "danielblnc mod only")
                    : GetResourceString("TxtSetupNrModeDanielOnlyShortLinux", "danielblnc mod only (fork)");
            }

            // "Mod + OptiScaler" locked (not removed — see the AMD-GPU lock just below for the same
            // reasoning) on Linux: confirmed directly against a real install that the mod produces zero
            // effect there — no neural rendering, no menu on End — once OptiScaler is also loaded.
            // Multiple D3D12 devices get created in that combination (OptiScaler's own dxgi.dll proxy
            // creates a second one) and the mod's own log shows it picking one via "first presented
            // swapchain" and explicitly ignoring the other as "not on our device" — very likely the
            // wrong one, since its per-frame hook (menu input, the actual NR pass) never runs on real
            // frames either way. Not fixable from an ini setting: tried the FG-shortcut collision, the
            // legacy/ImGui overlay split, and WndProc-hook-vs-GetAsyncKeyState — none changed it. This
            // is a hook-chain incompatibility between two closed-source DLLs, not something this app
            // can patch around. IsEnabled locked rather than removed from Items so a game that already
            // has this mode installed/pending from before still shows and can still be uninstalled.
            // Linux: no mode selector at all — the mod's version combo is the whole control ("None"
            // or a version), and OptiScaler's own version combo decides whether OptiScaler goes in
            // alongside it ("None" there = mod only). Confirmed on Cyberpunk 2077 + Proton-CachyOS
            // with bulacha3's fork that both run and open their menus together. CmbSetupNr stays as
            // the hidden carrier of the internal mode so the shared install/uninstall flow still works.
            // Windows works the same way, except a picked version always means "daniel-only" (the mod
            // and OptiScaler conflict there, so OptiScaler stays locked) — PanelDanielWithOptiInfo
            // points at 3zwr1's project for running both.
            if (dlssNrPanel != null) dlssNrPanel.IsVisible = false;
            if (dlssNrDanielPanel != null) Grid.SetColumn(dlssNrDanielPanel, 1);
            if (this.FindControl<TextBlock>("TxtDlssNrDanielVersionLbl") is { } modLbl)
                modLbl.Text = GetResourceString("TxtSetupNrLinuxModLbl", "Neural Rendering (AMD) — danielblnc mod");
            if (this.FindControl<Border>("BdDlssNrDanielVersionHelp") is { } modHelp)
                ToolTip.SetTip(modHelp, _platform.IsWindows()
                    ? GetResourceString("TxtSetupNrWindowsModTooltip",
                        "danielblnc's DLSS Neural Rendering mod for AMD GPUs. Pick a version to install it; OptiScaler's options stay locked while it is selected, since the two conflict on Windows. \"None\" here removes the mod.")
                    : GetResourceString("TxtSetupNrLinuxModTooltip",
                        "danielblnc's DLSS Neural Rendering mod for AMD GPUs, installed through bulacha3's Linux fork. Pick a version to install it together with the OptiScaler version selected above; set OptiScaler to \"None\" to install only the mod. \"None\" here removes the mod."));

            // The mod itself only targets AMD GPUs — stays visible (rather than hidden) so an already
            // pending/installed selection isn't yanked out from under the user (e.g. after swapping to
            // a different GPU), but locked so a non-AMD user can't start a doomed install. See
            // IsSetupNrGpuAllowed for why "unknown vendor" is treated as allowed, not locked.
            var setupNrGpuOk = IsSetupNrGpuAllowed();
            var cmbSetupNrGate = this.FindControl<ComboBox>("CmbSetupNr");
            if (cmbSetupNrGate != null)
            {
                cmbSetupNrGate.IsEnabled = setupNrGpuOk;
                ToolTip.SetTip(cmbSetupNrGate, setupNrGpuOk ? null : GetResourceString("TxtSetupNrRequiresAmdTooltip", "danielblnc's mod requires an AMD RDNA 3 or RDNA 4 GPU."));
            }
            // Restoring the selection re-derives locking/tabs/Modded-or-Daniel version lists via
            // CmbSetupNr_SelectionChanged (only actually fires on a real value change, so this is a
            // no-op on the second of LoadVersionsAsync's two PopulateVersionSelectors calls). While
            // actually installed, the mode shown is the one that's installed (InstalledDlssNrOnAmdMode)
            // rather than "none" — selecting "none" is what triggers the uninstall wizard, so it must
            // never be the state a re-open silently lands on for an installed mod.
            // A never-touched game (both flags unset) pre-selects the configured Settings default
            // instead of always "none" — see ManageDefaultVersionsWindow's AMD DLSS Neural Rendering
            // section. Still just a preselection: the user has to click Install like any other mode.
            // Gated on showExperimental too: turning that switch off must stop the default — and a
            // still-pending (not yet installed) selection — from having any effect, not just hide the
            // UI that configured it. Without this, disabling Experimental Features after staging
            // "daniel-only" left every OptiScaler option permanently locked with no visible control
            // left to undo it: CmbSetupNr lives inside BorderExperimentalZone, which is hidden right
            // along with it, but SetOptiScalerControlsLocked's lock stays in effect regardless.
            // Falling through to "none" here re-selects it below, which — via the normal "none" case
            // in CmbSetupNr_SelectionChanged — unlocks everything and clears the stale pending fields
            // the same way a deliberate switch-away would. An actual *install* (IsDlssNrOnAmdInstalled)
            // is real, persistent state and stays enforced/uninstallable regardless of this toggle.
            var targetSetupNrTag = _game.IsDlssNrOnAmdInstalled
                ? (_game.InstalledDlssNrOnAmdMode ?? "daniel-only")
                : ((showExperimental ? _game.PendingDlssNrOnAmdMode : null)
                    ?? (setupNrGpuOk && showExperimental ? componentService.Config.DefaultDlssNrOnAmdMode : null)
                    ?? "none");
            if (!_game.IsDlssNrOnAmdInstalled && !AmdNrBridgeService.IsModeOffered(targetSetupNrTag)) targetSetupNrTag = "none";
            _isPopulatingSetupNr = true;
            try { SelectCmbSetupNrTag(targetSetupNrTag); }
            finally { _isPopulatingSetupNr = false; }
            // Linux: the mod combo is always live (it carries "None"), not only once a mode is chosen —
            // the mode cases above already fill it, "none" doesn't (and re-selecting an unchanged tag
            // fires nothing).
            if (showExperimental && targetSetupNrTag == "none") SafeFireAndForget.Run(() => PopulateDlssNrDanielVersionComboAsync(), context: nameof(PopulateVersionSelectors));

            // This is the point where all five "hard" combos (OptiVersion/Extras/OptiPatcher/
            // NukemFG/Fakenvapi) have real selections for the first time — LoadVersionsAsync runs
            // fire-and-forget from the constructor, so UpdateStatus's own baseline capture (which
            // runs synchronously before this) sees empty combos and captures a null baseline. This
            // capture is what actually makes "Update config only" show up after window load.
            CaptureConfigOnlyBaseline();
            RefreshInstallActionAvailability();
        }

        private void PopulateOptiVersionCombo(ComponentManagementService componentService)
        {
            var allVersions = componentService.OptiScalerAvailableVersions;
            var betaVersions = componentService.BetaVersions;
            var nightlyVersions = componentService.NightlyVersions;
            // Exclude Setup NR's AMD wrapper builds (custom-amd-presr-*) — they're an internal
            // implementation detail of that wizard (see IsAmdWrapperVersion), never something the
            // user picks manually here. CacheManagementWindow already keeps them in their own
            // "Modded" tab; this combo has no such split, so filter them out of "Custom" instead.
            var customVersions = new HashSet<string>(
                _customVersions.Where(v => !ComponentManagementService.IsAmdWrapperVersion(v)),
                StringComparer.OrdinalIgnoreCase);
            var latestStable = componentService.LatestStableVersion;
            var latestBeta = componentService.LatestBetaVersion;
            var latestNightly = componentService.LatestNightlyVersion;

            string? latestInChannel = _optiShowingCustom ? null : _optiShowingNightly ? latestNightly : (_optiShowingBeta ? latestBeta : latestStable);
            string latestBadgeColor = _optiShowingNightly ? "#0EA5E9" : _optiShowingBeta ? "#D4A017" : "#7C3AED";

            var cmbOptiVersion = this.FindControl<ComboBox>("CmbOptiVersion");
            if (cmbOptiVersion == null) return;

            cmbOptiVersion.SelectionChanged -= CmbOptiVersion_SelectionChanged;
            cmbOptiVersion.Items.Clear();

            // "None" always comes first, in every channel — lets the user do a DLL-only swap
            // (see ExecuteDllSwapAsync) without installing OptiScaler at all. Never auto-selected
            // by the logic below; only reached if the user picks it manually.
            cmbOptiVersion.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtOptiVersionNone", "None"), Tag = "none" });

            if (allVersions.Count == 0 && !_optiShowingCustom)
            {
                cmbOptiVersion.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtNoOptiDetected", "No version detected"), IsEnabled = false });
                cmbOptiVersion.SelectedIndex = 0;
                cmbOptiVersion.IsEnabled = true;
                cmbOptiVersion.SelectionChanged += CmbOptiVersion_SelectionChanged;
                UpdateInstallButtonsForSwapState();
                RefreshInstallActionAvailability();
                return;
            }

            System.Collections.Generic.List<string> versionsToShow;
            if (_optiShowingCustom)
                versionsToShow = allVersions.Where(v => customVersions.Contains(v)).ToList();
            else
                versionsToShow = allVersions.Where(v => !customVersions.Contains(v) &&
                    nightlyVersions.Contains(v) == _optiShowingNightly &&
                    betaVersions.Contains(v) == _optiShowingBeta).ToList();

            if (versionsToShow.Count == 0)
            {
                cmbOptiVersion.Items.Add(new ComboBoxItem { Content = "No versions available", IsEnabled = false });
                cmbOptiVersion.SelectedIndex = 0;
                cmbOptiVersion.IsEnabled = true;
                cmbOptiVersion.SelectionChanged += CmbOptiVersion_SelectionChanged;
                UpdateInstallButtonsForSwapState();
                RefreshInstallActionAvailability();
                return;
            }

            cmbOptiVersion.IsEnabled = true;

            foreach (var ver in versionsToShow)
            {
                bool isLatest = string.Equals(ver, latestInChannel, StringComparison.OrdinalIgnoreCase);
                ComboBoxItem cbi;
                if (isLatest)
                {
                    var stack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
                    stack.Children.Add(new TextBlock { Text = ver, VerticalAlignment = VerticalAlignment.Center });
                    stack.Children.Add(new Border
                    {
                        CornerRadius = new CornerRadius(4),
                        Background = new SolidColorBrush(Color.Parse(latestBadgeColor)),
                        Padding = new Thickness(5, 1),
                        Child = new TextBlock { Text = "LATEST", FontSize = 10, Foreground = Brushes.White, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center }
                    });
                    cbi = new ComboBoxItem { Content = stack, Tag = ver };
                }
                else
                {
                    cbi = new ComboBoxItem { Content = ver, Tag = ver };
                }
                cmbOptiVersion.Items.Add(cbi);
            }

            // HelixSR is installed via its own panel (PanelHelixSRVersion) — not through the
            // OptiScaler version combo, to avoid the dead "helixsr:" download path.

            // Select version: try to match config default if it's in this channel, else select first
            // real version (latest). Index 0 is always "None" and is never picked here — it only
            // gets selected by explicit user action, per the DLL-swap feature's requirement that it
            // never becomes a silent default.
            int selectedIndex = 1;
            var configDefault = componentService.EffectiveDefaultOptiScalerVersion;
            bool defaultInChannel = !string.IsNullOrEmpty(configDefault) &&
                (_optiShowingCustom
                    ? customVersions.Contains(configDefault)
                    : !customVersions.Contains(configDefault) &&
                      nightlyVersions.Contains(configDefault) == _optiShowingNightly &&
                      betaVersions.Contains(configDefault) == _optiShowingBeta);
            if (defaultInChannel)
            {
                for (int i = 1; i < cmbOptiVersion.Items.Count; i++)
                {
                    if (cmbOptiVersion.Items[i] is ComboBoxItem ci &&
                        string.Equals(ci.Tag?.ToString(), configDefault, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedIndex = i;
                        break;
                    }
                }
            }

            cmbOptiVersion.SelectedIndex = selectedIndex;
            UpdateCheckboxStatesForVersion(cmbOptiVersion);
            cmbOptiVersion.SelectionChanged += CmbOptiVersion_SelectionChanged;
            // The handler is detached while rebuilding the list, so a programmatic switch
            // from None to the first version must update the install-state explicitly.
            UpdateInstallButtonsForSwapState();
            RefreshInstallActionAvailability();
        }

        private void SelectOptiVersion(string version)
        {
            var cmb = this.FindControl<ComboBox>("CmbOptiVersion");
            if (cmb == null) return;
            for (int i = 0; i < cmb.Items.Count; i++)
            {
                if (cmb.Items[i] is ComboBoxItem item && string.Equals(item.Tag?.ToString(), version, StringComparison.OrdinalIgnoreCase))
                {
                    cmb.SelectedIndex = i;
                    break;
                }
            }
        }

        private void UpdateOptiChannelButtons()
        {
            var btnStable = this.FindControl<Button>("BtnOptiStable");
            var btnBeta = this.FindControl<Button>("BtnOptiBeta");
            var btnNightly = this.FindControl<Button>("BtnOptiNightly");
            var btnCustom = this.FindControl<Button>("BtnOptiCustom");
            if (btnStable == null || btnBeta == null || btnNightly == null) return;

            void SetActive(Button b) { b.Classes.Remove("BtnSecondary"); b.Classes.Add("BtnPrimary"); }
            void SetInactive(Button b) { b.Classes.Remove("BtnPrimary"); b.Classes.Add("BtnSecondary"); }

            if (_optiShowingCustom)
            {
                SetInactive(btnStable);
                SetInactive(btnBeta);
                SetInactive(btnNightly);
                if (btnCustom != null) SetActive(btnCustom);
            }
            else if (_optiShowingNightly)
            {
                SetInactive(btnStable);
                SetInactive(btnBeta);
                SetActive(btnNightly);
                if (btnCustom != null) SetInactive(btnCustom);
            }
            else if (_optiShowingBeta)
            {
                SetInactive(btnStable);
                SetActive(btnBeta);
                SetInactive(btnNightly);
                if (btnCustom != null) SetInactive(btnCustom);
            }
            else
            {
                SetActive(btnStable);
                SetInactive(btnBeta);
                SetInactive(btnNightly);
                if (btnCustom != null) SetInactive(btnCustom);
            }
        }

        private async void BtnOptiStable_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                if (!_optiShowingBeta && !_optiShowingNightly && !_optiShowingCustom) return;
                _optiShowingBeta = false;
                _optiShowingNightly = false;
                _optiShowingCustom = false;
                UpdateOptiChannelButtons();
                if (_cachedComponentService != null)
                    PopulateOptiVersionCombo(_cachedComponentService);
                await WarnIfMfgEnablerNeedsNightlyAsync();
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnOptiStable_Click));
            }
        }

        private async void BtnOptiBeta_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                if (_optiShowingBeta) return;
                _optiShowingBeta = true;
                _optiShowingNightly = false;
                _optiShowingCustom = false;
                UpdateOptiChannelButtons();
                if (_cachedComponentService != null)
                    PopulateOptiVersionCombo(_cachedComponentService);
                await WarnIfMfgEnablerNeedsNightlyAsync();
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnOptiBeta_Click));
            }
        }

        /// <summary>Warns when the user switches to an OptiScaler version that doesn't ship
        /// FGNvngxReplacement while this game has MFG with DLSS Enabler configured. Known-old
        /// stable/beta versions (&lt;= 0.9.5) always warn, same as before; a newer version is only
        /// warned about if it's not already confirmed (via its own cached OptiScaler.ini) to
        /// support it — see FrameGenerationConfigurationService.UsesNightlyFrameGenerationSchema.</summary>
        private async Task WarnIfMfgEnablerNeedsNightlyAsync()
        {
            var settings = _game.FrameGenerationSettings;
            var mfgWithEnabler = settings?.Route != FrameGenerationRoute.Disabled &&
                settings?.Output == FrameGenerationOutput.DlssG &&
                settings?.NvngxReplacement is FrameGenerationNvngxReplacement.Arturs or FrameGenerationNvngxReplacement.Combo;
            if (mfgWithEnabler && !CurrentlySelectedOptiScalerVersionSupportsNvngxReplacement())
            {
                await ShowToastAsync(GetResourceString("TxtMfgWrongChannelToast",
                    "MFG may not work with the selected OptiScaler version — a Nightly version is recommended."));
            }
        }

        /// <summary>True when the OptiScaler version currently selected in CmbOptiVersion is known
        /// (by channel, by version number, or by probing its cached OptiScaler.ini) to ship
        /// FGNvngxReplacement/[DLSSG]. See FrameGenerationConfigurationService.UsesNightlyFrameGenerationSchema
        /// for how unverified future versions are resolved without needing a client update.</summary>
        private bool CurrentlySelectedOptiScalerVersionSupportsNvngxReplacement()
        {
            var cmbOptiVersion = this.FindControl<ComboBox>("CmbOptiVersion");
            var selectedVersion = (cmbOptiVersion?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            if (string.IsNullOrEmpty(selectedVersion) || selectedVersion.Equals("none", StringComparison.OrdinalIgnoreCase))
                return false;
            return FrameGenerationConfigurationService.UsesNightlyFrameGenerationSchema(selectedVersion);
        }

        private void BtnOptiNightly_Click(object? sender, RoutedEventArgs e)
        {
            if (_optiShowingNightly) return;
            _optiShowingNightly = true;
            _optiShowingBeta = false;
            _optiShowingCustom = false;
            UpdateOptiChannelButtons();
            if (_cachedComponentService != null)
                PopulateOptiVersionCombo(_cachedComponentService);
        }

        private void BtnOptiCustom_Click(object? sender, RoutedEventArgs e)
        {
            if (_optiShowingCustom) return;
            _optiShowingCustom = true;
            _optiShowingBeta = false;
            _optiShowingNightly = false;
            UpdateOptiChannelButtons();
            if (_cachedComponentService != null)
                PopulateOptiVersionCombo(_cachedComponentService);
        }

        /// <summary>
        /// Populates CmbExtrasVersion with available Extras versions + a "None" option.
        /// Selects the default based on GPU generation: RDNA 4 → None, others → global default or latest.
        /// </summary>
        private void PopulateExtrasComboBox(ComponentManagementService componentService)
        {
            var cmb = this.FindControl<ComboBox>("CmbExtrasVersion");
            if (cmb == null) return;

            if (!_extrasTabInitialized)
            {
                var defaultVersion = componentService.Config.DefaultExtrasVersion;
                if (!string.IsNullOrWhiteSpace(defaultVersion) &&
                    !defaultVersion.Equals("none", StringComparison.OrdinalIgnoreCase))
                {
                    _extrasVariant = componentService.GetDefaultExtrasVariant(defaultVersion);
                }
                _extrasTabInitialized = true;
            }

            UpdateExtrasVariantButtons();

            cmb.SelectionChanged -= CmbExtrasVersion_SelectionChanged;
            cmb.Items.Clear();

            var versions = componentService.ExtrasAvailableVersions
                .Where(version => componentService.GetExtrasDllVariant(version) == _extrasVariant)
                .ToList();
            var latestInVariant = versions.FirstOrDefault();
            cmb.IsEnabled = true;

            // Option 0: None — always present and pickable, even if no versions were found for this
            // variant (repo fetch failed, FP8 repo empty, ...). Never lock the whole combo: that left
            // the user stuck on whatever variant they'd last selected with no way to opt out.
            cmb.Items.Add(new ComboBoxItem { Content = "None", Tag = "none", Classes = { "SentinelOption" } });

            if (versions.Count == 0)
            {
                cmb.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtNoVersions", "No versions available"), IsEnabled = false });
                cmb.SelectedIndex = 0;
                cmb.SelectionChanged += CmbExtrasVersion_SelectionChanged;
                return;
            }

            var customExtrasVersions = componentService.CustomExtrasVersions;
            foreach (var ver in versions)
            {
                var isLatest = string.Equals(ver, latestInVariant, StringComparison.OrdinalIgnoreCase);
                var stack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
                stack.Children.Add(new TextBlock { Text = componentService.GetExtrasDllDisplayName(ver), VerticalAlignment = VerticalAlignment.Center });
                if (isLatest)
                {
                    stack.Children.Add(new Border
                    {
                        CornerRadius = new CornerRadius(4),
                        Background = new SolidColorBrush(Color.Parse("#7C3AED")),
                        Padding = new Thickness(5, 1),
                        Child = new TextBlock { Text = "LATEST", FontSize = 10, Foreground = Brushes.White, FontWeight = Avalonia.Media.FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center }
                    });
                }
                if (customExtrasVersions.Contains(ver))
                {
                    stack.Children.Add(new Border
                    {
                        CornerRadius = new CornerRadius(4),
                        Background = new SolidColorBrush(Color.Parse("#6B7280")),
                        Padding = new Thickness(5, 1),
                        Child = new TextBlock { Text = "CUSTOM", FontSize = 10, Foreground = Brushes.White, FontWeight = Avalonia.Media.FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center }
                    });
                }
                cmb.Items.Add(new ComboBoxItem { Content = stack, Tag = ver });
            }

            // Determine default selection
            bool isRdna4OrRdna3 = false;
            bool isRdna2 = false;
            GpuInfo? gpu = null;
            if (_gpuService != null)
            {
                try
                {
                    gpu = GpuSelectionHelper.GetPreferredGpu(_gpuService, componentService.Config.DefaultGpuId);
                    isRdna4OrRdna3 = GpuSelectionHelper.IsRdna4(gpu) || GpuSelectionHelper.IsRdna3(gpu);
                    isRdna2 = GpuSelectionHelper.IsRdna2(gpu);
                }
                catch (Exception ex) { DebugWindow.Log($"[ManageGame] GPU detection failed: {ex.Message}"); }
            }

            // Determine target index
            int targetIndex = 0; // Default to None (index 0)
            var globalDefault = componentService.Config.DefaultExtrasVersion;

            if (globalDefault == ComponentManagementService.LatestAvailableTag)
            {
                // "Latest version available" (set from Manage Default Versions) means the newest
                // release in the variant tab it was saved from that this GPU can run.
                var latest = ComponentManagementService.GetLatestExtrasVersion(versions, gpu);
                targetIndex = latest == null ? 0 : versions.IndexOf(latest) + 1;
            }
            else if (!string.IsNullOrEmpty(globalDefault))
            {
                if (globalDefault.Equals("none", StringComparison.OrdinalIgnoreCase))
                {
                    targetIndex = 0;
                }
                else
                {
                    // Global preference exists (e.g. "v1.0.0"), find it in items
                    for (int i = 1; i < cmb.Items.Count; i++)
                    {
                        var itemVer = (cmb.Items[i] as ComboBoxItem)?.Tag?.ToString();
                        if (itemVer == globalDefault)
                        {
                            targetIndex = i;
                            break;
                        }
                    }

                    // If not found (e.g. it was an old version), fallback logic:
                    if (targetIndex == 0)
                    {
                        // Applying same "intelligent" logic if user's favorite version is gone
                        if (!isRdna4OrRdna3 && versions.Count > 0)
                        {
                            var automaticVersion = componentService.GetAutomaticExtrasVersion(versions, gpu, isRdna2);
                            targetIndex = automaticVersion == null ? 0 : versions.IndexOf(automaticVersion) + 1;
                        }
                    }
                }
            }
            else
            {
                // No global default preference set (DefaultExtrasVersion is null/empty)
                // → Use "intelligent" logic
                if (!isRdna4OrRdna3 && versions.Count > 0)
                {
                    var automaticVersion = componentService.GetAutomaticExtrasVersion(versions, gpu, isRdna2);
                    targetIndex = automaticVersion == null ? 0 : versions.IndexOf(automaticVersion) + 1;
                }
                else
                {
                    targetIndex = 0; // None
                }
            }

            cmb.SelectedIndex = targetIndex;
            cmb.SelectionChanged += CmbExtrasVersion_SelectionChanged;
        }  // end PopulateExtrasComboBox

        private void UpdateExtrasVariantButtons()
        {
            var int8 = this.FindControl<Button>("BtnExtrasInt8");
            var fp8 = this.FindControl<Button>("BtnExtrasFp8");
            if (int8 == null || fp8 == null) return;

            void SetActive(Button button)
            {
                button.Classes.Remove("BtnSecondary");
                button.Classes.Add("BtnPrimary");
            }

            void SetInactive(Button button)
            {
                button.Classes.Remove("BtnPrimary");
                button.Classes.Add("BtnSecondary");
            }

            if (_extrasVariant == Fsr4DllVariant.Int8)
            {
                SetActive(int8);
                SetInactive(fp8);
            }
            else
            {
                SetInactive(int8);
                SetActive(fp8);
            }
        }

        private void BtnExtrasInt8_Click(object? sender, RoutedEventArgs e)
        {
            if (_extrasVariant == Fsr4DllVariant.Int8) return;
            _extrasVariant = Fsr4DllVariant.Int8;
            if (_cachedComponentService != null)
                PopulateExtrasComboBox(_cachedComponentService);
        }

        private void BtnExtrasFp8_Click(object? sender, RoutedEventArgs e)
        {
            if (_extrasVariant == Fsr4DllVariant.Fp8) return;
            _extrasVariant = Fsr4DllVariant.Fp8;
            if (_cachedComponentService != null)
                PopulateExtrasComboBox(_cachedComponentService);
        }

        private static Border CreateFsr4VariantBadge(Fsr4DllVariant variant) => new()
        {
            CornerRadius = new CornerRadius(4),
            Background = new SolidColorBrush(Color.Parse(variant == Fsr4DllVariant.Fp8 ? "#2563EB" : "#16A34A")),
            Padding = new Thickness(5, 1),
            Child = new TextBlock { Text = variant == Fsr4DllVariant.Fp8 ? "FP8" : "INT8", FontSize = 10, Foreground = Brushes.White, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center }
        };

        /// <summary>
        /// Recomputes the Auto/Manual-Install vs. Auto/Manual-Swap-DLL button state whenever either
        /// CmbOptiVersion or CmbExtrasVersion changes. See the DLL-swap plan's state matrix:
        /// Opti=none &amp; Extras=none → disabled; Opti=none &amp; Extras=version → swap-mode labels;
        /// anything with a real Opti version → normal install labels (handled by UpdateStatus).
        /// </summary>
        private void CmbExtrasVersion_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            var cmb = sender as ComboBox;
            var tag = (cmb?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            if (!string.IsNullOrEmpty(tag) && !tag.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                // Mutual exclusivity: selecting an Extras (FSR4 swap) version clears any real
                // HelixSR selection, mirroring the HelixSR <-> OptiScaler pattern.
                var helixCmb = this.FindControl<ComboBox>("CmbHelixSRVersion");
                if (helixCmb != null)
                {
                    var helixTag = (helixCmb.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                    if (!string.IsNullOrEmpty(helixTag) && !helixTag.Equals("none", StringComparison.OrdinalIgnoreCase))
                    {
                        ResetHelixSRSelection();
                        // OptiScaler is "None" here (HelixSR forced it): Injection goes back to locked.
                        UpdateLockedOptionsForNoneSelection(true);
                        UpdateInstallButtonsForSwapState();
                        RefreshInstallActionAvailability();
                    }
                }
            }

            UpdateInstallButtonsForSwapState();
            RefreshInstallActionAvailability();
        }

        /// <summary>
        /// Populates CmbOptiPatcherVersion with available OptiPatcher versions + a "None" option.
        /// Respects the configured DefaultOptiPatcherVersion from settings.
        /// </summary>
        private void PopulateOptiPatcherComboBox(ComponentManagementService componentService)
        {
            var cmb = this.FindControl<ComboBox>("CmbOptiPatcherVersion");
            if (cmb == null) return;

            cmb.Items.Clear();

            // Option 0: None (default — opt-in)
            cmb.Items.Add(new ComboBoxItem { Content = "None", Tag = "none", Classes = { "SentinelOption" } });

            var versions = componentService.OptiPatcherAvailableVersions;
            foreach (var ver in versions)
            {
                var isLatest = ver == componentService.LatestOptiPatcherVersion;
                cmb.Items.Add(BuildVersionItem(ver, isBeta: false, isLatest: isLatest));
            }

            int targetIndex = 0;

            // The wiki's Compatibility List flags this game as needing OptiPatcher — auto-select
            // the latest version instead of falling back to the user's saved global default.
            var latestVersion = componentService.LatestOptiPatcherVersion;
            // "Auto" (or unset) is the default from Manage Default Versions — only then does the
            // compatibility list get to auto-pick the latest version. An explicitly pinned default
            // is now respected instead of always being overridden.
            var configuredPatcherDefault = componentService.Config.DefaultOptiPatcherVersion;
            var patcherIsAuto = string.IsNullOrEmpty(configuredPatcherDefault) ||
                                 configuredPatcherDefault.Equals("auto", StringComparison.OrdinalIgnoreCase);
            var wantsAutoLatest = patcherIsAuto && _compatEntry != null && _compatEntry.OptiPatcherSupported && !string.IsNullOrEmpty(latestVersion);
            var targetVersion = wantsAutoLatest ? latestVersion : configuredPatcherDefault;

            if (!string.IsNullOrEmpty(targetVersion) && !targetVersion.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 1; i < cmb.Items.Count; i++)
                {
                    if (cmb.Items[i] is ComboBoxItem ci &&
                        string.Equals(ci.Tag?.ToString(), targetVersion, StringComparison.OrdinalIgnoreCase))
                    {
                        targetIndex = i;
                        break;
                    }
                }
            }

            cmb.SelectedIndex = targetIndex;
        }

        /// <summary>
        /// Populates CmbNukemFGVersion with cached NukemFG versions + "None" + "Manage versions…" option.
        /// </summary>
        private void PopulateNukemFGComboBox(ComponentManagementService componentService)
        {
            var cmb = this.FindControl<ComboBox>("CmbNukemFGVersion");
            if (cmb == null) return;

            cmb.Items.Clear();

            // Option 0: None (default — opt-in)
            cmb.Items.Add(new ComboBoxItem { Content = "None", Tag = "none", Classes = { "SentinelOption" } });

            var versions = componentService.GetDownloadedNukemFGVersions();
            foreach (var ver in versions)
            {
                cmb.Items.Add(new ComboBoxItem { Content = ver, Tag = ver });
            }

            // Last option: Manage versions...
            cmb.Items.Add(ComboActionItemHelper.Build(this, "Manage versions…", "__manage__"));

            // Pre-select configured default
            var savedNukemFG = componentService.Config.DefaultNukemFGVersion;
            if (savedNukemFG == ComponentManagementService.LatestAvailableTag)
                savedNukemFG = versions.FirstOrDefault();
            cmb.SelectedIndex = 0;
            if (!string.IsNullOrEmpty(savedNukemFG) && !savedNukemFG.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 1; i < cmb.Items.Count; i++)
                {
                    if ((cmb.Items[i] as ComboBoxItem)?.Tag?.ToString() == savedNukemFG)
                    {
                        cmb.SelectedIndex = i;
                        break;
                    }
                }
            }

            cmb.SelectionChanged += (s, e) =>
            {
                if (cmb.SelectedItem is ComboBoxItem item && item.Tag?.ToString() == "__manage__")
                {
                    // Reset selection to None
                    cmb.SelectedIndex = 0;
                    // Open CacheManagementWindow
                    var cacheWindow = new CacheManagementWindow("nukemfg");
                    cacheWindow.ShowDialog(this);
                }
            };
        }

        /// <summary>
        /// Populates CmbFakenvapiVersion with available Fakenvapi versions + "None" + "Manage versions…".
        /// Shows a "latest" badge on the latest version.
        /// </summary>
        private void PopulateFakenvapiComboBox(ComponentManagementService componentService)
        {
            var cmb = this.FindControl<ComboBox>("CmbFakenvapiVersion");
            if (cmb == null) return;

            cmb.Items.Clear();

            // Option 0: None (default — opt-in)
            cmb.Items.Add(new ComboBoxItem { Content = "None", Tag = "none", Classes = { "SentinelOption" } });

            var versions = componentService.FakenvapiAvailableVersions;
            foreach (var ver in versions)
            {
                var isLatest = ver == componentService.LatestFakenvapiVersion;
                cmb.Items.Add(BuildVersionItem(ver, isBeta: false, isLatest: isLatest));
            }

            // Last option: Manage versions…
            cmb.Items.Add(ComboActionItemHelper.Build(this, "Manage versions…", "__manage__"));

            // Pre-select configured default
            var savedFakenvapi = componentService.Config.DefaultFakenvapiVersion;
            if (savedFakenvapi == ComponentManagementService.LatestAvailableTag)
                savedFakenvapi = componentService.LatestFakenvapiVersion;
            cmb.SelectedIndex = 0;
            if (!string.IsNullOrEmpty(savedFakenvapi) && !savedFakenvapi.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 1; i < cmb.Items.Count; i++)
                {
                    if ((cmb.Items[i] as ComboBoxItem)?.Tag?.ToString() == savedFakenvapi)
                    {
                        cmb.SelectedIndex = i;
                        break;
                    }
                }
            }

            cmb.SelectionChanged += (s, e) =>
            {
                if (cmb.SelectedItem is ComboBoxItem item && item.Tag?.ToString() == "__manage__")
                {
                    cmb.SelectedIndex = 0;
                    var cacheWindow = new CacheManagementWindow("fakenvapi");
                    cacheWindow.ShowDialog(this);
                }
            };
        }
    }
}
