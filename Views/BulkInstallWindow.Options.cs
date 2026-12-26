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

public partial class BulkInstallWindow
{
    private void UpdateCheckboxStatesForVersion(ComboBox? cmb)
    {
        if (cmb == null) return;

        var selectedTag = (cmb?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
        bool isBeta = !string.IsNullOrEmpty(selectedTag) && _componentService.BetaVersions.Contains(selectedTag);
        bool isNightly = !string.IsNullOrEmpty(selectedTag) && _componentService.NightlyVersions.Contains(selectedTag);
        bool isNone = string.Equals(selectedTag, "none", StringComparison.OrdinalIgnoreCase);

        // Stable/Beta 0.9+ bundle both components. Nightly resolves Fakenvapi automatically
        // per game when fakenvapi.dll is absent, so its manual selector remains disabled.
        // "None" means no OptiScaler install at all, so neither component applies either.
        // Shared with ManageGameWindow/ManageDefaultVersionsWindow — its regex tolerates the "v"
        // prefix some tags carry, which the local copy this replaced did not.
        bool includedInPackage = !isNightly && ManageGameWindow.IsVersionGreaterOrEqual(selectedTag, 0, 9);
        bool disableFakenvapi = isNightly || includedInPackage || isNone;
        bool disableNukemFG = isNightly || includedInPackage || isNone;

        UpdateLockedOptionsForNoneSelection(isNone);

        var cmbFakenvapi = this.FindControl<ComboBox>("CmbFakenvapiVersion");
        var cmbNukemFG = this.FindControl<ComboBox>("CmbNukemFGVersion");

        if (disableFakenvapi)
        {
            if (cmbFakenvapi != null)
            {
                cmbFakenvapi.IsEnabled = false;
                cmbFakenvapi.SelectedIndex = 0; // Reset to "None"
                ToolTip.SetTip(cmbFakenvapi, includedInPackage
                    ? GetResourceString("TxtIncludedInOptiScaler09", "Included in OptiScaler 0.9+")
                    : null);
            }
        }
        else if (cmbFakenvapi != null)
        {
            cmbFakenvapi.IsEnabled = true;
            ToolTip.SetTip(cmbFakenvapi, null);
        }

        if (disableNukemFG)
        {
            if (cmbNukemFG != null)
            {
                cmbNukemFG.IsEnabled = false;
                cmbNukemFG.SelectedIndex = 0; // Reset to "None"
                ToolTip.SetTip(cmbNukemFG, GetResourceString("TxtIncludedInOptiScaler09", "Included in OptiScaler 0.9+"));
            }
        }
        else if (cmbNukemFG != null)
        {
            cmbNukemFG.IsEnabled = true;
            ToolTip.SetTip(cmbNukemFG, null);
        }
    }

    /// <summary>
    /// OptiScaler = "None" means there's nothing installed to configure, so lock every option
    /// that only makes sense alongside an actual OptiScaler install (a bare FSR4 DLL swap
    /// doesn't touch any of these). Mirrors ManageGameWindow.UpdateLockedOptionsForNoneSelection.
    /// </summary>
    private void UpdateLockedOptionsForNoneSelection(bool isNone)
    {
        var cmbInjection = this.FindControl<ComboBox>("CmbInjectionMethod");
        var cmbOptiPatcher = this.FindControl<ComboBox>("CmbOptiPatcherVersion");
        var cmbProfile = this.FindControl<ComboBox>("CmbProfile");
        var btnFrameGeneration = this.FindControl<Button>("BtnFrameGeneration");
        var cmbUpscalingQuality = this.FindControl<ComboBox>("CmbUpscalingQuality");
        var cmbOutputUpscaler = this.FindControl<ComboBox>("CmbOutputUpscaler");
        var cmbSpoofing = this.FindControl<ComboBox>("CmbSpoofing");
        var cmbRenodx = this.FindControl<ComboBox>("CmbRenodxVersion");

        bool enabled = !isNone;
        if (cmbInjection != null) cmbInjection.IsEnabled = enabled;
        if (cmbOptiPatcher != null) cmbOptiPatcher.IsEnabled = enabled;
        if (cmbProfile != null) cmbProfile.IsEnabled = enabled;
        if (btnFrameGeneration != null) btnFrameGeneration.IsEnabled = enabled;
        if (cmbUpscalingQuality != null) cmbUpscalingQuality.IsEnabled = enabled;
        if (cmbOutputUpscaler != null) cmbOutputUpscaler.IsEnabled = enabled;
        if (cmbSpoofing != null) cmbSpoofing.IsEnabled = enabled;
        if (cmbRenodx != null) cmbRenodx.IsEnabled = enabled;
    }

    private void PopulateProfileSelector()
    {
        var cmbProfile = this.FindControl<ComboBox>("CmbProfile");
        if (cmbProfile == null) return;

        _isUpdatingProfiles = true;
        cmbProfile.SelectionChanged -= CmbProfile_SelectionChanged;
        cmbProfile.Items.Clear();

        var profiles = _profileService.GetAllProfiles();
        foreach (var profile in profiles)
        {
            var item = new ComboBoxItem { Content = profile.Name, Tag = profile };
            ToolTip.SetTip(item, profile.Description);
            cmbProfile.Items.Add(item);
        }

        cmbProfile.Items.Add(new ComboBoxItem
        {
            Content = GetResourceString("TxtNewProfileOption", "+ New Profile"),
            Tag = NewProfileTag
        });

        // GetDefaultProfile() always returns the built-in profile — it doesn't know about
        // Config.DefaultProfileName. Prefer the configured default (matching ManageGameWindow's own
        // resolution) and only fall back to GetDefaultProfile() when it's unset or no longer exists.
        var configuredDefaultName = _componentService.Config.DefaultProfileName;
        var defaultName = !string.IsNullOrWhiteSpace(configuredDefaultName) && profiles.Any(p => p.Name.Equals(configuredDefaultName, StringComparison.OrdinalIgnoreCase))
            ? configuredDefaultName
            : _profileService.GetDefaultProfile()?.Name;
        var selectedIndex = profiles.FindIndex(p => p.Name == defaultName);
        cmbProfile.SelectedIndex = selectedIndex >= 0 ? selectedIndex : Math.Max(0, profiles.Count - 1);

        if (profiles.Count > 0 && cmbProfile.SelectedIndex >= 0 && cmbProfile.SelectedIndex < profiles.Count)
            _lastSelectedProfileName = profiles[cmbProfile.SelectedIndex].Name;

        cmbProfile.SelectionChanged += CmbProfile_SelectionChanged;
        _isUpdatingProfiles = false;
    }

    private void PopulateOutputUpscalerSelector()
    {
        var combo = this.FindControl<ComboBox>("CmbOutputUpscaler");
        if (combo == null) return;

        _isUpdatingOutputUpscaler = true;
        try
        {
            combo.Items.Clear();
            combo.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtOutputUpscalerDefault", "Default"), Tag = OutputUpscalerBackend.Default, Classes = { "SentinelOption" } });
            combo.Items.Add(new ComboBoxItem { Content = "FSR 2", Tag = OutputUpscalerBackend.Fsr2 });
            combo.Items.Add(new ComboBoxItem { Content = "FSR 3", Tag = OutputUpscalerBackend.Fsr3 });
            combo.Items.Add(new ComboBoxItem { Content = "FSR 4", Tag = OutputUpscalerBackend.Fsr4 });
            combo.Items.Add(new ComboBoxItem { Content = "XeSS", Tag = OutputUpscalerBackend.XeSS });
            combo.Items.Add(new ComboBoxItem { Content = "DLSS", Tag = OutputUpscalerBackend.Dlss });

            // Pre-select the configured default — SelectionChanged is suppressed by
            // _isUpdatingOutputUpscaler here, so _outputUpscalerSettings must be set to match
            // explicitly rather than relying on that handler.
            var defaultBackend = _componentService.Config.DefaultOutputUpscalerBackend ?? OutputUpscalerBackend.Default;
            var selectedIndex = 0;
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if ((combo.Items[i] as ComboBoxItem)?.Tag is OutputUpscalerBackend tag && tag == defaultBackend)
                {
                    selectedIndex = i;
                    break;
                }
            }
            combo.SelectedIndex = selectedIndex;
            _outputUpscalerSettings.Backend = defaultBackend;
        }
        finally
        {
            _isUpdatingOutputUpscaler = false;
        }
    }

    private void CmbOutputUpscaler_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingOutputUpscaler || sender is not ComboBox combo
            || combo.SelectedItem is not ComboBoxItem item
            || item.Tag is not OutputUpscalerBackend selected)
            return;

        _outputUpscalerSettings.Backend = selected;
    }

    /// <summary>
    /// Batch counterpart to ManageGameWindow's per-game quality selector, seeded from the
    /// DefaultUpscalingQualityPreset/DefaultUpscalingCustomRatio pair configured in Manage Default
    /// Versions — the same defaults MainWindow's Quick Install applies. Item list is built with
    /// ManageGameWindow.AddUpscalingQualityItem so the two stay in sync.
    /// </summary>
    private void PopulateUpscalingQualitySelector()
    {
        var combo = this.FindControl<ComboBox>("CmbUpscalingQuality");
        if (combo == null) return;

        _isUpdatingUpscalingQuality = true;
        try
        {
            combo.Items.Clear();
            ManageGameWindow.AddUpscalingQualityItem(combo, GetResourceString("TxtQualityGameControlled", "Game controlled"), UpscalingQualityPreset.GameControlled, isSentinel: true);
            ManageGameWindow.AddUpscalingQualityItem(combo, GetResourceString("TxtQualityNativeAa", "Native AA"), UpscalingQualityPreset.NativeAa);
            ManageGameWindow.AddUpscalingQualityItem(combo, GetResourceString("TxtQualityUltraQuality", "Ultra Quality"), UpscalingQualityPreset.UltraQuality);
            ManageGameWindow.AddUpscalingQualityItem(combo, GetResourceString("TxtQualityQuality", "Quality"), UpscalingQualityPreset.Quality);
            ManageGameWindow.AddUpscalingQualityItem(combo, GetResourceString("TxtQualityBalanced", "Balanced"), UpscalingQualityPreset.Balanced);
            ManageGameWindow.AddUpscalingQualityItem(combo, GetResourceString("TxtQualityPerformance", "Performance"), UpscalingQualityPreset.Performance);
            ManageGameWindow.AddUpscalingQualityItem(combo, GetResourceString("TxtQualityUltraPerformance", "Ultra Performance"), UpscalingQualityPreset.UltraPerformance);

            var fontIcons = this.FindResource("FontIcons") as FontFamily;
            combo.Items.Add(ComboActionItemHelper.Build(this, GetResourceString("TxtCustom", "Custom"),
                UpscalingQualityPreset.Custom, glyph: "", glyphFontFamily: fontIcons));

            var selected = _componentService.Config.DefaultUpscalingQualityPreset ?? UpscalingQualityPreset.GameControlled;

            _upscalingQualitySettings.Preset = selected;
            _upscalingQualitySettings.CustomRatio = _componentService.Config.DefaultUpscalingCustomRatio ?? 1.5;

            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (combo.Items[i] is ComboBoxItem item && item.Tag is UpscalingQualityPreset preset && preset == selected)
                {
                    combo.SelectedIndex = i;
                    break;
                }
            }
        }
        finally
        {
            _isUpdatingUpscalingQuality = false;
        }
    }

    private void SelectUpscalingQualityPreset(UpscalingQualityPreset selected)
    {
        var combo = this.FindControl<ComboBox>("CmbUpscalingQuality");
        if (combo == null) return;

        _isUpdatingUpscalingQuality = true;
        try
        {
            for (int i = 0; i < combo.Items.Count; i++)
            {
                if (combo.Items[i] is ComboBoxItem item && item.Tag is UpscalingQualityPreset preset && preset == selected)
                {
                    combo.SelectedIndex = i;
                    break;
                }
            }
            _upscalingQualitySettings.Preset = selected;
        }
        finally
        {
            _isUpdatingUpscalingQuality = false;
        }
    }

    private async void CmbUpscalingQuality_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        try
        {
            if (_isUpdatingUpscalingQuality || sender is not ComboBox combo
                || combo.SelectedItem is not ComboBoxItem item
                || item.Tag is not UpscalingQualityPreset selected)
                return;

            if (selected == UpscalingQualityPreset.Custom)
            {
                _qualityCustomHandledForOpen = true;
                await HandleCustomUpscalingQualitySelectionAsync();
                return;
            }

            _upscalingQualitySettings.Preset = selected;
        }
        catch (Exception handlerException)
        {
            SafeFireAndForget.Report(handlerException, context: nameof(CmbUpscalingQuality_SelectionChanged));
        }
    }

    private void CmbUpscalingQuality_DropDownOpened(object? sender, EventArgs e)
        => _qualityCustomHandledForOpen = false;

    private async void CmbUpscalingQuality_DropDownClosed(object? sender, EventArgs e)
    {
        try
        {
            if (_isUpdatingUpscalingQuality || _qualityCustomHandledForOpen
                || sender is not ComboBox combo
                || combo.SelectedItem is not ComboBoxItem item
                || item.Tag is not UpscalingQualityPreset.Custom)
                return;

            _qualityCustomHandledForOpen = true;
            await HandleCustomUpscalingQualitySelectionAsync();
        }
        catch (Exception handlerException)
        {
            SafeFireAndForget.Report(handlerException, context: nameof(CmbUpscalingQuality_DropDownClosed));
        }
    }

    /// <summary>Same custom-ratio dialog ManageGameWindow / ManageDefaultVersionsWindow use.
    /// Cancelling restores the previous preset instead of leaving "Custom" selected.</summary>
    private async Task HandleCustomUpscalingQualitySelectionAsync()
    {
        var previousPreset = _upscalingQualitySettings.Preset;
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        var outputResolution = screen == null
            ? new PixelSize(2560, 1440)
            : new PixelSize(screen.Bounds.Width, screen.Bounds.Height);

        var dialog = new UpscalingQualityCustomWindow(this, _upscalingQualitySettings.CustomRatio, outputResolution);
        var result = await dialog.ShowDialog<double?>(this);
        if (result == null)
        {
            SelectUpscalingQualityPreset(previousPreset);
            return;
        }

        _upscalingQualitySettings.CustomRatio = result.Value;
        _upscalingQualitySettings.Preset = UpscalingQualityPreset.Custom;
    }

    /// <summary>Batch counterpart to ManageGameWindow's per-game Spoofing selector. Nothing is
    /// installed yet here, so there's no ini to preselect from — pre-selects the configured default
    /// (Config.DefaultDxgiSpoofing) instead, same "Auto"/unset -> index 0 fallback as the injection
    /// method selector above.</summary>
    private void PopulateSpoofingComboBox()
    {
        var cmb = this.FindControl<ComboBox>("CmbSpoofing");
        if (cmb == null) return;

        cmb.Items.Clear();
        cmb.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtOptionAuto", "Auto"), Tag = "auto", Classes = { "SentinelOption" } });
        cmb.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtOptionEnabled", "Enabled"), Tag = "true" });
        cmb.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtOptionDisabled", "Disabled"), Tag = "false" });

        cmb.SelectedIndex = 0;
        var defaultSpoofing = _componentService.Config.DefaultDxgiSpoofing;
        if (!string.IsNullOrEmpty(defaultSpoofing))
        {
            for (int i = 0; i < cmb.Items.Count; i++)
            {
                if ((cmb.Items[i] as ComboBoxItem)?.Tag?.ToString() == defaultSpoofing)
                {
                    cmb.SelectedIndex = i;
                    break;
                }
            }
        }
    }

    /// <summary>
    /// RenoDX (experimental, opt-in), batch flavour: only "None" and "Auto". The per-game cached
    /// addon list ManageGameWindow offers is meaningless across a batch — each selected game needs
    /// its own addon, so "Auto" resolves one per game at install time (see BtnInstall_Click).
    /// </summary>
    private void PopulateRenodxComboBox()
    {
        var panel = this.FindControl<StackPanel>("PanelRenodxVersion");
        var cmb = this.FindControl<ComboBox>("CmbRenodxVersion");
        if (panel == null || cmb == null) return;

        panel.IsVisible = _componentService.Config.ShowExperimentalFeatures;
        if (!panel.IsVisible) return;

        cmb.Items.Clear();
        cmb.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtOptionNone", "None"), Tag = "none", Classes = { "SentinelOption" } });
        cmb.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtOptionAuto", "Auto"), Tag = "auto", Classes = { "SentinelOption" } });

        // Mirrors ManageGameWindow: a saved default of "auto" preselects Auto, anything else
        // (a per-game file path) has no batch meaning and falls back to None.
        var savedRenodx = _componentService.Config.DefaultRenodxVersion;
        cmb.SelectedIndex = string.Equals(savedRenodx, "auto", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }

    // Narrowed from "any AMD GPU" to RDNA 3/4 specifically — see GpuSelectionHelper.IsRdna3OrRdna4
    // for why (same gate as ManageGameWindow/ManageDefaultVersionsWindow).
    private bool IsAmdDefaultGpu()
    {
        if (_gpuService == null) return true;
        var gpu = GpuSelectionHelper.GetPreferredGpu(_gpuService, _componentService.Config.DefaultGpuId);
        return gpu == null || GpuSelectionHelper.IsRdna3OrRdna4(gpu);
    }

    /// <summary>
    /// Gates the experimental zone (RenoDX + Setup NR) exactly like ManageGameWindow and
    /// ManageDefaultVersionsWindow do for their own copies of the same Border/Chip pair: hidden
    /// unless ShowExperimentalFeatures, with the Setup NR panels further locked to AMD hardware,
    /// which is the only vendor the mod supports. Seeds the mode from Config.DefaultDlssNrOnAmdMode
    /// — the same default MainWindow's Quick Install applies.
    /// </summary>
    private void PopulateDlssNrOnAmdSection()
    {
        var showExperimental = _componentService.Config.ShowExperimentalFeatures;
        var isAmd = IsAmdDefaultGpu();
        DebugWindow.Log($"[BulkInstall][SetupNr] PopulateDlssNrOnAmdSection: ShowExperimentalFeatures={showExperimental}, isAmd={isAmd}, DefaultDlssNrOnAmdMode='{_componentService.Config.DefaultDlssNrOnAmdMode}'.");

        var zone = this.FindControl<Control>("BorderExperimentalZone");
        if (zone != null) zone.IsVisible = showExperimental;
        var chip = this.FindControl<Control>("BorderExperimentalChip");
        if (chip != null) chip.IsVisible = showExperimental;

        var panelMode = this.FindControl<Control>("PanelDlssNrOnAmd");
        if (panelMode != null) panelMode.IsVisible = showExperimental && isAmd;
        var panelDaniel = this.FindControl<Control>("PanelDlssNrDanielVersion");
        if (panelDaniel != null) panelDaniel.IsVisible = showExperimental && isAmd;

        // Same as Manage — no mode selector; the mod combo ("None" or a version) is the whole
        // control. Linux installs the batch's OptiScaler version alongside it; Windows installs the
        // mod alone (see SelectedSetupNrMode).
        {
            if (panelMode != null) panelMode.IsVisible = false;
            if (this.FindControl<TextBlock>("TxtDlssNrDanielVersionLbl") is { } modLbl)
                modLbl.Text = GetResourceString("TxtSetupNrLinuxModLbl", "Neural Rendering (AMD) — danielblnc mod");
            if (this.FindControl<Border>("BdDlssNrDanielVersionHelp") is { } modHelp)
                ToolTip.SetTip(modHelp, _platform.IsWindows()
                    ? GetResourceString("TxtSetupNrWindowsModTooltip",
                        "danielblnc's DLSS Neural Rendering mod for AMD GPUs. Pick a version to install it; OptiScaler's options stay locked while it is selected, since the two conflict on Windows. \"None\" here removes the mod.")
                    : GetResourceString("TxtSetupNrLinuxModTooltip",
                        "danielblnc's DLSS Neural Rendering mod for AMD GPUs, installed through bulacha3's Linux fork. Pick a version to install it together with the OptiScaler version selected above; set OptiScaler to \"None\" to install only the mod. \"None\" here removes the mod."));
            if (showExperimental && isAmd) SafeFireAndForget.Run(() => PopulateDlssNrDanielVersionComboAsync(), context: nameof(PopulateDlssNrOnAmdSection));
        }
    }

    // A picked mod version: on Linux the mod goes in with the batch's OptiScaler, on Windows alone.
    private string SelectedSetupNrMode =>
        (this.FindControl<ComboBox>("CmbDlssNrDanielVersion")?.SelectedItem as ComboBoxItem)?.Tag is string v && v != "none"
            ? (_platform.IsWindows() ? "daniel-only" : "daniel-and-opti") : "none";

    private void CmbSetupNr_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        var tag = (sender as ComboBox)?.SelectedItem is ComboBoxItem item ? item.Tag as string : null;
        ApplySetupNrSelection(tag);
    }

    /// <summary>Every other install option besides the Setup NR pair — mirrors
    /// ManageDefaultVersionsWindow.DefaultOptionsControlNames: "daniel-only" runs the mod standalone
    /// with no OptiScaler at all, so none of these apply. Grid parents cover their child tab buttons
    /// for free (Avalonia disables input on children of a disabled control).</summary>
    private static readonly string[] SetupNrLockedControlNames =
    {
        "GridOptiTabs", "CmbOptiVersion", "GridExtrasTabs", "CmbExtrasVersion",
        "CmbOptiPatcherVersion", "CmbFakenvapiVersion", "CmbNukemFGVersion",
        "CmbInjectionMethod", "CmbProfile", "BtnFrameGeneration",
        "CmbUpscalingQuality", "CmbOutputUpscaler", "CmbSpoofing", "CmbRenodxVersion",
    };

    private void SetSetupNrOptionsLocked(bool locked)
    {
        foreach (var name in SetupNrLockedControlNames)
        {
            var control = this.FindControl<Control>(name);
            if (control != null) control.IsEnabled = !locked;
        }
    }

    /// <summary>Mirrors ManageDefaultVersionsWindow.ApplyDlssNrOnAmdModeSelection: the Daniel
    /// version combo enables/populates and "daniel-only" locks every other option.
    /// "daniel-and-opti" keeps the normal OptiScaler channels — AMD-NR-bridge is applied on top of
    /// whichever version is picked.</summary>
    private void ApplySetupNrSelection(string? tag)
    {
        var mode = tag ?? "none";
        DebugWindow.Log($"[BulkInstall][SetupNr] ApplySetupNrSelection mode='{mode}'.");
        SetSetupNrOptionsLocked(mode == "daniel-only");
        UpdateSelectionCount();

        var cmbDaniel = this.FindControl<ComboBox>("CmbDlssNrDanielVersion");
        if (mode == "none")
        {
            if (cmbDaniel != null) { cmbDaniel.IsEnabled = false; cmbDaniel.Items.Clear(); }
            return;
        }

        SafeFireAndForget.Run(() => PopulateDlssNrDanielVersionComboAsync(), context: nameof(ApplySetupNrSelection));
    }

    /// <summary>Populates CmbDlssNrDanielVersion from danielblnc's own releases — same source and
    /// "pick a specific one, defaulting to latest" shape as ManageDefaultVersionsWindow's
    /// PopulateDefaultDlssNrDanielVersionComboAsync, seeded from the version pinned there.</summary>
    private async Task PopulateDlssNrDanielVersionComboAsync()
    {
        var cmb = this.FindControl<ComboBox>("CmbDlssNrDanielVersion");
        if (cmb == null) return;

        cmb.SelectionChanged -= CmbDlssNrDanielVersion_SelectionChanged;
        cmb.Items.Clear();
        cmb.IsEnabled = false;

        var isLinux = !_platform.IsWindows();
        List<DlssNrOnAmdRelease> releases;
        try
        {
            releases = isLinux ? await _viewServices.DlssNrLinuxWrapper.GetReleasesAsync() : await _dlssNrService.GetReleasesAsync();
        }
        catch (Exception ex)
        {
            DebugWindow.Log($"[BulkInstall][SetupNr] Could not list {(isLinux ? "Linux fork" : "danielblnc")} releases: {ex.Message}");
            releases = new List<DlssNrOnAmdRelease>();
        }

        if (releases.Count == 0)
        {
            cmb.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtNoOptiDetected", "No version detected"), IsEnabled = false });
            cmb.SelectedIndex = 0;
            return;
        }

        // "None" first — the combo is the whole mod control. Pre-selected from the Settings
        // default ("none" mode → None).
        const int offset = 1;
        cmb.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtSetupNrModeNone", "None"), Tag = "none" });
        for (int i = 0; i < releases.Count; i++)
            cmb.Items.Add(ManageGameWindow.BuildVersionItem(releases[i].Version, isBeta: false, isLatest: i == 0));

        var saved = _componentService.Config.DefaultDlssNrOnAmdDanielVersion;
        var targetIndex = string.IsNullOrEmpty(saved) ? -1 : releases.FindIndex(r => string.Equals(r.Version, saved, StringComparison.OrdinalIgnoreCase));
        if ((_componentService.Config.DefaultDlssNrOnAmdMode ?? "none") == "none")
            cmb.SelectedIndex = 0;
        else
            cmb.SelectedIndex = (targetIndex >= 0 ? targetIndex : 0) + offset;
        cmb.IsEnabled = true;
        cmb.SelectionChanged += CmbDlssNrDanielVersion_SelectionChanged;
        SetSetupNrOptionsLocked(SelectedSetupNrMode == "daniel-only");
        UpdateSelectionCount();
        UpdateLinuxNrInfo();
    }

    private void CmbDlssNrDanielVersion_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        SetSetupNrOptionsLocked(SelectedSetupNrMode == "daniel-only");
        UpdateSelectionCount();
        UpdateLinuxNrInfo();
    }

    /// <summary>Linux: with a mod version picked, each game gets the mod next to the batch's
    /// OptiScaler version — say so, same as Manage.</summary>
    private void UpdateLinuxNrInfo()
    {
        var panel = this.FindControl<Border>("PanelBulkLinuxNrWithOptiInfo");
        var text = this.FindControl<TextBlock>("TxtBulkLinuxNrWithOptiInfo");
        if (panel == null || text == null) return;
        panel.IsVisible = !_platform.IsWindows() && SelectedSetupNrMode == "daniel-and-opti";
        text.Text = GetResourceString("TxtSetupNrLinuxBulkWithOptiInfo",
            "On Linux the mod and OptiScaler work together: each game gets the mod alongside the OptiScaler version selected for the batch.");
    }

    private string GetResourceString(string key, string fallback)
    {
        return Application.Current?.TryFindResource(key, out var res) == true && res is string str ? str : fallback;
    }
}
