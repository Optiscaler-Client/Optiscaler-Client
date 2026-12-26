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
        /// <summary>Drives the whole "Setup NR" mode switch. Also fires on programmatic selection (e.g.
        /// PopulateVersionSelectors restoring state on window reopen), which is deliberate — it means
        /// reopening the window re-derives locking/tabs/version lists from Game state for free instead
        /// of needing separate restore logic.</summary>
        /// <summary>Warns before installing danielblnc's mod on a game that already has a regular
        /// OptiScaler install. Returns true to go ahead, false to fall back to "none".</summary>
        private async Task<bool> ConfirmDanielOnlyOverOptiScalerAsync()
        {
            // Belt and braces: ShowDialog throws "Cannot show window with non-visible owner" if this
            // window hasn't been shown yet. Callers must not reach here during construction, but
            // a silent "go ahead" beats crashing the app if one ever does.
            if (!IsVisible) return true;

            var dialog = new ConfirmDialog(this,
                GetResourceString("TxtSetupNrOverOptiTitle", "OptiScaler is already installed"),
                GetResourceString("TxtSetupNrOverOptiMsg",
                    "This game already has OptiScaler installed. Adding the standalone mod on top of it " +
                    "is a known-bad combination: both hook Direct3D 12 independently and the game " +
                    "usually crashes before it opens.\n\nTo use both, pick \"Mod + OptiScaler\" instead " +
                    "— it installs a build that integrates neural rendering, which is the supported " +
                    "way.\n\nInstall the standalone mod anyway?"),
                confirmText: GetResourceString("TxtSetupNrOverOptiConfirmBtn", "Install anyway"));

            return await dialog.ShowDialog<bool>(this);
        }

        private async void CmbSetupNr_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            try
            {
                var cmb = this.FindControl<ComboBox>("CmbSetupNr");
                var tag = (cmb?.SelectedItem as ComboBoxItem)?.Tag as string;
                if (tag == null) return;

                var btnInstallManual = this.FindControl<Button>("BtnInstallManual");

                switch (tag)
                {
                    case "none":
                        // Reached either by explicit user choice (including the dedicated "Uninstall mod"
                        // button, which just re-selects this tag — see BtnUninstall_Click) or as the
                        // natural default when nothing is pending/installed — PopulateVersionSelectors
                        // only ever pre-selects "none" when Game.IsDlssNrOnAmdInstalled is false, so an
                        // installed mod always starts pre-selected on its actual mode instead, and this
                        // branch only runs an uninstall on a real, deliberate switch away from it.
                        bool wasInstalled = _game.IsDlssNrOnAmdInstalled;
                        if (wasInstalled)
                        {
                            if (!await UninstallDanielModOnly())
                            {
                                // Still installed — put the selector back on the installed mode.
                                SelectCmbSetupNrTag(_game.InstalledDlssNrOnAmdMode ?? "daniel-only");
                                return;
                            }
                            _game.IsDlssNrOnAmdInstalled = false;
                            _game.DlssNrOnAmdVersion = null;
                            _game.InstalledDlssNrOnAmdMode = null;
                        }
                        _game.PendingDlssNrOnAmdMode = null;
                        _game.PendingDlssNrOnAmdVersion = null;
                        SetOptiScalerControlsLocked(false);
                        SetAmdNrBridgePanelVisible(false);
                        var dlssNrLinuxWarningNone = this.FindControl<Control>("PanelDlssNrLinuxWrapperWarning");
                        if (dlssNrLinuxWarningNone != null) dlssNrLinuxWarningNone.IsVisible = false;
                        SetDanielOnlyDx12InfoVisible(false);
                        if (_cachedComponentService != null)
                        {
                            UpdateOptiChannelButtons();
                            PopulateOptiVersionCombo(_cachedComponentService);
                        }
                        if (!_modComboDriving) SafeFireAndForget.Run(() => PopulateDlssNrDanielVersionComboAsync(), context: nameof(CmbSetupNr_SelectionChanged)); // back to "None"
                        if (btnInstallManual != null) btnInstallManual.IsVisible = true;
                        // Fire-and-forget: ShowToastAsync runs its own multi-second fade loop before
                        // returning, and awaiting it here would delay UpdateStatus() below (which is what
                        // actually hides the "Uninstall mod" button) until the toast finishes animating —
                        // the button stayed visible for the toast's whole duration instead of updating
                        // immediately once the uninstall itself is done.
                        if (wasInstalled) SafeFireAndForget.Run(() => ShowToastAsync(GetResourceString("TxtSetupNrUninstalledDone", "Mod uninstalled.")), context: nameof(CmbSetupNr_SelectionChanged));
                        break;

                    case "daniel-only":
                        // Stacking the standalone mod on top of a regular OptiScaler install is a real
                        // runtime conflict, not just an unsupported layout: the mod creates its own
                        // throwaway D3D12 device for probing, OptiScaler's D3D12CreateDevice hook adopts
                        // it as the game's, and when the mod releases it OptiScaler is left tracking a
                        // dead device — the game then faults inside D3D12Core.dll while creating its
                        // swapchain. "Mod + OptiScaler" avoids this by adding AMD-NR-bridge, which
                        // coordinates the two instead of leaving them racing for the same device.
                        // Warn rather than block: the user may be deliberately testing the combination.
                        // Skipped while populating (see _isPopulatingSetupNr) and when the mod is
                        // already installed — then the combo is just reflecting existing state, not a
                        // new install to warn about.
                        if (_platform.IsWindows() && !_isPopulatingSetupNr && _game.IsOptiscalerInstalled &&
                            !_game.IsDlssNrOnAmdInstalled &&
                            !await ConfirmDanielOnlyOverOptiScalerAsync())
                        {
                            SelectCmbSetupNrTag("none");
                            return;
                        }
                        // Linux: reopening a game that already has the mod only reflects it — the mod
                        // version combo is what makes a (re)install pending there.
                        if (_platform.IsWindows() || !(_isPopulatingSetupNr && _game.IsDlssNrOnAmdInstalled))
                            _game.PendingDlssNrOnAmdMode = "daniel-only";
                        // Only Windows needs OptiScaler out of the way; on Linux they run together.
                        SetOptiScalerControlsLocked(_platform.IsWindows());
                        ResetHelixSRSelection();
                        SetAmdNrBridgePanelVisible(false);
                        // Both Install buttons are shown for this mode (see UpdateStatus's danielOnlyPending
                        // block below, which runs right after this switch and is authoritative for their
                        // visibility/labels) — nothing to set here.
                        // PanelFsr4SwapOnlyHint/PanelModdedWarning live outside PanelOptiScalerVersion (so
                        // SetOptiScalerControlsLocked doesn't hide them) and PopulateOptiVersionCombo
                        // isn't called for this mode — hide both explicitly instead of leaving whichever
                        // was showing before this switch.
                        var betaInfoPanelDanielOnly = this.FindControl<Border>("PanelFsr4SwapOnlyHint");
                        var moddedWarningPanelDanielOnly = this.FindControl<Border>("PanelModdedWarning");
                        var dlssNrLinuxWarningDanielOnly = this.FindControl<Control>("PanelDlssNrLinuxWrapperWarning");
                        if (betaInfoPanelDanielOnly != null) betaInfoPanelDanielOnly.IsVisible = false;
                        if (moddedWarningPanelDanielOnly != null) moddedWarningPanelDanielOnly.IsVisible = false;
                        if (dlssNrLinuxWarningDanielOnly != null) dlssNrLinuxWarningDanielOnly.IsVisible = !_platform.IsWindows();
                        SetDanielOnlyDx12InfoVisible(true);
                        if (!_modComboDriving) SafeFireAndForget.Run(() => PopulateDlssNrDanielVersionComboAsync(), context: nameof(CmbSetupNr_SelectionChanged));
                        break;

                    case "daniel-and-opti":
                        if (_platform.IsWindows() || !(_isPopulatingSetupNr && _game.IsDlssNrOnAmdInstalled))
                            _game.PendingDlssNrOnAmdMode = "daniel-and-opti";
                        SetDanielOnlyDx12InfoVisible(false);
                        SetOptiScalerControlsLocked(false);
                        SetAmdNrBridgePanelVisible(_platform.IsWindows());
                        if (btnInstallManual != null) btnInstallManual.IsVisible = true;
                        var dlssNrLinuxWarningModeB = this.FindControl<Control>("PanelDlssNrLinuxWrapperWarning");
                        if (dlssNrLinuxWarningModeB != null) dlssNrLinuxWarningModeB.IsVisible = !_platform.IsWindows();
                        UpdateCheckboxStatesForVersion(this.FindControl<ComboBox>("CmbOptiVersion"));
                        if (!_modComboDriving) SafeFireAndForget.Run(() => PopulateDlssNrDanielVersionComboAsync(), context: nameof(CmbSetupNr_SelectionChanged));
                        SafeFireAndForget.Run(() => PopulateAmdNrBridgeVersionComboAsync(), context: nameof(CmbSetupNr_SelectionChanged));
                        break;
                }

                UpdateStatus();
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(CmbSetupNr_SelectionChanged));
            }
        }

        private void SetDanielOnlyDx12InfoVisible(bool visible)
        {
            if (this.FindControl<Border>("PanelDanielOnlyDx12Info") is { } panel) panel.IsVisible = visible;
            if (this.FindControl<Border>("PanelDanielWithOptiInfo") is { } withOpti) withOpti.IsVisible = visible && _platform.IsWindows();
        }

        private void TxtDanielWithOptiLink_PointerPressed(object? sender, PointerPressedEventArgs e) =>
            PlatformServiceFactory.CreateShellService().OpenUrl("https://github.com/3zwr1/AMD-NR---OptiScaler/releases");

        /// <summary>Windows only: a pending install of a danielblnc version with its own graphical
        /// installer (see DlssNrOnAmdService.HasGuiInstaller) opens that installer instead of running
        /// headlessly — say so up front.</summary>
        private void UpdateDanielGuiInstallerInfo()
        {
            if (this.FindControl<Border>("PanelDanielGuiInstallerInfo") is { } panel)
                panel.IsVisible = _platform.IsWindows() && _game.PendingDlssNrOnAmdMode != null &&
                                  DlssNrOnAmdService.HasGuiInstaller(_game.PendingDlssNrOnAmdVersion);
            // "Mod + OptiScaler": the proxy DLL warning the old wizard used to give lives here now.
            if (this.FindControl<TextBlock>("TxtDanielGuiInstallerInfo") is { } txt)
                txt.Text = _game.PendingDlssNrOnAmdMode == "daniel-and-opti"
                    ? GetResourceString("TxtSetupNrGuiInstallerInfoModeB", "From v0.3.3 on, danielblnc's mod comes with its own installer. When you install, it opens so you can complete the installation there. IMPORTANT: for the proxy DLL, pick one DIFFERENT from dxgi.dll (e.g. dbghelp.dll) — OptiScaler is installed as dxgi.dll afterwards.")
                    : GetResourceString("TxtSetupNrGuiInstallerInfo", "From v0.3.3 on, danielblnc's mod comes with its own installer. When you install, it opens so you can complete the installation there.");
        }

        private void SelectCmbSetupNrTag(string tag)
        {
            var cmb = this.FindControl<ComboBox>("CmbSetupNr");
            if (cmb?.Items == null) return;
            foreach (var item in cmb.Items)
            {
                if (item is ComboBoxItem cbi && string.Equals(cbi.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
                {
                    cmb.SelectedItem = cbi;
                    return;
                }
            }
        }

        /// <summary>Locks (or unlocks) every OptiScaler-related option when danielblnc's mod alone
        /// ("daniel-only" Setup NR mode) is pending or installed — that mode is standalone and
        /// directly incompatible with OptiScaler, so nothing OptiScaler-related should be touchable.
        /// Targets whole option *panels* rather than individual tab buttons/combos: Avalonia computes
        /// IsEnabled effectively through the visual ancestor chain, so disabling the panel keeps every
        /// descendant genuinely non-interactive even when something else (e.g. a tab click handler
        /// re-populating its combo) later sets a child control's own IsEnabled back to true — which is
        /// exactly what let CmbOptiVersion stay pickable and the INT8/FP8 tabs re-unlock CmbExtrasVersion
        /// under the old per-leaf-control list.</summary>
        // PanelExtrasVersion (FSR 4 DLL Swap) deliberately excluded: unlike everything else here, it
        // doesn't touch OptiScaler at all — it's a passive drop-in replacement of the game's own
        // FidelityFX upscaler DLL (amd_fidelityfx_dx12.dll/amdxcffx64.dll/amdxc64.dll), no D3D12/DXGI
        // proxy or Present hook involved, so it doesn't conflict with danielblnc's mod the way
        // OptiScaler's own injection does (see the daniel-and-opti Linux lock's own notes on that
        // conflict). Kept selectable during "daniel-only" so it can be combined with the mod —
        // ExecuteInstallAsync's Mode A branch runs the swap right after the mod install succeeds.
        private static readonly string[] OptiScalerOptionPanelNames =
        {
            "PanelOptiScalerVersion", "PanelInjectionMethod", "PanelOptiPatcherVersion",
            "PanelProfile", "PanelFrameGeneration", "PanelUpscalingQuality", "PanelSpoofingHost",
            "PanelOutputUpscaler", "PanelFakenvapiVersion", "PanelNukemFGVersion", "PanelRenodxVersion",
            "PanelHelixSRVersion",
        };

        private void SetOptiScalerControlsLocked(bool locked)
        {
            var enabled = !locked;
            foreach (var name in OptiScalerOptionPanelNames)
            {
                var control = this.FindControl<Control>(name);
                if (control != null) control.IsEnabled = enabled;
            }
        }

        /// <summary>Disables (stays visible, greyed out) every OptiScaler option panel, the
        /// RenoDX (PanelRenodxVersion, already one of OptiScalerOptionPanelNames). Deliberately does NOT
        /// touch BorderExperimentalZone itself: CmbSetupNr and CmbDlssNrDanielVersion live directly
        /// inside it (not under any locked child panel) and must stay interactive — CmbSetupNr is the
        /// only way out of daniel-only mode, and CmbDlssNrDanielVersion lets the version still be
        /// changed while it's the only thing installed. Also deliberately does NOT touch
        /// InstallBtnGroup: while daniel-only is pending, Install must stay enabled (see UpdateStatus's
        /// single-button override) so the user can actually run the pending install; once daniel-only
        /// is fully installed, its buttons are hidden outright instead (also UpdateStatus), making their
        /// enabled state moot.</summary>
        private void SetInstallOptionsEnabled(bool enabled)
        {
            foreach (var name in OptiScalerOptionPanelNames)
            {
                var control = this.FindControl<Control>(name);
                if (control != null) control.IsEnabled = enabled;
            }
        }

        /// <summary>Shows the AMD-NR-bridge version selector — only relevant for "Mod + OptiScaler".</summary>
        private void SetAmdNrBridgePanelVisible(bool visible)
        {
            if (this.FindControl<Control>("PanelAmdNrBridgeVersion") is { } panel) panel.IsVisible = visible;
        }

        /// <summary>"Mod + OptiScaler" installed with the discontinued MatheusGViana wrapper build
        /// (no bridge recorded) — still works; reinstalling migrates it (see ExecuteInstallAsync).</summary>
        private bool IsLegacyWrapperInstall() =>
            _game.IsDlssNrOnAmdInstalled && _game.InstalledDlssNrOnAmdMode == AmdNrBridgeService.BridgeMode &&
            !AmdNrBridgeService.UsesBridge(_game) &&
            _game.OptiscalerVersion != null && ComponentManagementService.IsAmdWrapperVersion(_game.OptiscalerVersion);

        /// <summary>"Mod + OptiScaler" pending or installed — the OptiScaler install gets
        /// AMD-NR-bridge on top.</summary>
        private bool IsAmdNrBridgeModeActive() => _platform.IsWindows() && (
            _game.PendingDlssNrOnAmdMode == AmdNrBridgeService.BridgeMode ||
            (_game.IsDlssNrOnAmdInstalled && _game.InstalledDlssNrOnAmdMode == AmdNrBridgeService.BridgeMode));

        /// <summary>Linux: tells the user what Install will put in when a mod version is picked —
        /// the mod together with the selected OptiScaler version, or only the mod when OptiScaler is
        /// "None". Hidden on Windows, with Experimental Features off, or with the mod at "None".
        /// Returns whether it is shown — it replaces the FSR 4 Swap hint then.</summary>
        private bool UpdateLinuxNrInfo()
        {
            var panel = this.FindControl<Border>("PanelLinuxNrWithOptiInfo");
            var text = this.FindControl<TextBlock>("TxtLinuxNrWithOptiInfo");
            if (panel == null || text == null) return false;
            var modTag = (this.FindControl<ComboBox>("CmbDlssNrDanielVersion")?.SelectedItem as ComboBoxItem)?.Tag as string;
            var show = !_platform.IsWindows() &&
                (_cachedComponentService?.Config.ShowExperimentalFeatures ?? false) &&
                !string.IsNullOrEmpty(modTag) && modTag != "none" && IsSetupNrGpuAllowed();
            panel.IsVisible = show;
            if (!show) return false;
            text.Text = IsOptiScalerNoneSelected()
                ? GetResourceString("TxtSetupNrLinuxModOnlyInfo", "OptiScaler is set to \"None\": only the mod will be installed.")
                : GetResourceString("TxtSetupNrLinuxWithOptiInfo", "On Linux the mod and OptiScaler work together: it will be installed alongside the selected OptiScaler version. Set OptiScaler to \"None\" to install only the mod.");
            return true;
        }

        private bool IsOptiScalerNoneSelected() => string.Equals(
            (this.FindControl<ComboBox>("CmbOptiVersion")?.SelectedItem as ComboBoxItem)?.Tag?.ToString(),
            "none", StringComparison.OrdinalIgnoreCase);

        /// <summary>Populates CmbAmdNrBridgeVersion with GoldenNights/AMD-NR-bridge's releases for
        /// "Mod + OptiScaler", pre-selecting the version this game already has, else the one pinned
        /// in Settings, else the latest. Starts downloading the selection in the background.</summary>
        private async Task PopulateAmdNrBridgeVersionComboAsync()
        {
            var cmb = this.FindControl<ComboBox>("CmbAmdNrBridgeVersion");
            if (cmb == null) return;

            cmb.SelectionChanged -= CmbAmdNrBridgeVersion_SelectionChanged;
            cmb.Items.Clear();
            cmb.IsEnabled = false;

            List<DlssNrOnAmdRelease> releases;
            try
            {
                releases = await _amdNrBridgeService.GetReleasesAsync();
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[SetupNr] Could not list AMD-NR-bridge releases: {ex.Message}");
                releases = new List<DlssNrOnAmdRelease>();
            }

            if (releases.Count == 0)
            {
                cmb.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtNoOptiDetected", "No version detected"), IsEnabled = false });
                cmb.SelectedIndex = 0;
            }
            else
            {
                for (int i = 0; i < releases.Count; i++)
                    cmb.Items.Add(BuildVersionItem(releases[i].Version, isBeta: false, isLatest: i == 0));

                var preferred = _game.AmdNrBridgeVersion ?? _cachedComponentService?.Config.DefaultAmdNrBridgeVersion;
                var targetIndex = string.IsNullOrEmpty(preferred) ? -1 : releases.FindIndex(r => string.Equals(r.Version, preferred, StringComparison.OrdinalIgnoreCase));
                cmb.SelectedIndex = targetIndex >= 0 ? targetIndex : 0;
                cmb.IsEnabled = true;
                StartAmdNrBridgeDownload(releases[cmb.SelectedIndex].Version);
            }

            cmb.SelectionChanged += CmbAmdNrBridgeVersion_SelectionChanged;
        }

        private void CmbAmdNrBridgeVersion_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            var version = ((sender as ComboBox)?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            if (!string.IsNullOrEmpty(version)) StartAmdNrBridgeDownload(version);
        }

        /// <summary>Background download as soon as a bridge version is picked. The service shares one
        /// in-flight download per version, so PrepareAmdNrBridgeVersionAsync awaiting the same version
        /// later never downloads it twice.</summary>
        private void StartAmdNrBridgeDownload(string version)
        {
            if (!_platform.IsWindows() || _amdNrBridgeService.IsCached(version)) return;
            _amdNrBridgeService.DownloadAsync(version).ContinueWith(t =>
            {
                if (t.IsFaulted)
                    DebugWindow.Log($"[SetupNr] Background download of AMD-NR-bridge {version} failed: {t.Exception?.GetBaseException().Message}");
            }, TaskScheduler.Default);
        }

        /// <summary>Resolves the AMD-NR-bridge version to use for this install (CmbAmdNrBridgeVersion,
        /// else the pinned default, else the latest), makes sure it is downloaded and records it on
        /// the game — EnsureAppliedAsync applies it after the OptiScaler install. Shows the error and
        /// returns false when no version can be obtained.</summary>
        private async Task<bool> PrepareAmdNrBridgeVersionAsync()
        {
            var picked = (this.FindControl<ComboBox>("CmbAmdNrBridgeVersion")?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            try
            {
                var version = await _amdNrBridgeService.ResolveVersionAsync(picked ?? _cachedComponentService?.Config.DefaultAmdNrBridgeVersion)
                    ?? throw new InvalidOperationException(GetResourceString("TxtSetupNrBridgeNoRelease", "No AMD-NR-bridge release is available."));
                await _amdNrBridgeService.DownloadAsync(version);
                _game.AmdNrBridgeVersion = version;
                return true;
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[SetupNr] AMD-NR-bridge download failed: {ex.Message}");
                await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                    string.Format(GetResourceString("TxtSetupNrBridgeDownloadFailedFormat", "Could not download AMD-NR-bridge: {0}"), UserErrorFormatter.Describe(ex)),
                    isAlert: true).ShowDialog<object>(this);
                return false;
            }
        }

        /// <summary>Applies AMD-NR-bridge after anything in this window wrote OptiScaler.ini (a full
        /// install or a config-only apply). No-op for games not using it. On failure the partial
        /// bridge is removed and the error shown; returns false.</summary>
        private async Task<bool> ApplyAmdNrBridgeAfterIniWriteAsync(string gameDir)
        {
            // Linux: no bridge — OptiScaler next to the NR mod only needs its ini values, and the game
            // counts as "Mod + OptiScaler" from now on (also when OptiScaler is added to a game that
            // already had the mod on its own).
            if (!_platform.IsWindows())
            {
                if (_game.IsDlssNrOnAmdInstalled)
                {
                    _game.InstalledDlssNrOnAmdMode = AmdNrBridgeService.BridgeMode;
                    AmdNrBridgeService.ApplyLinuxModSettings(gameDir);
                }
                return true;
            }
            if (!AmdNrBridgeService.UsesBridge(_game)) return true;
            try
            {
                await _amdNrBridgeService.EnsureAppliedAsync(_game, gameDir);
                return true;
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[SetupNr] AMD-NR-bridge could not be applied: {ex.Message}");
                AmdNrBridgeService.RemoveFromGame(_game, gameDir);
                await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                    string.Format(GetResourceString("TxtSetupNrBridgeApplyFailedFormat",
                        "AMD-NR-bridge could not be applied: {0}\n\nOptiScaler itself was installed. Reinstall from Manage to try again."), UserErrorFormatter.Describe(ex)),
                    isAlert: true).ShowDialog<object>(this);
                return false;
            }
        }

        /// <summary>Populates CmbDlssNrDanielVersion (danielblnc's own mod version) — shared by both NR
        /// modes, since both eventually run its installer via DlssNrOnAmdWizardWindow to generate the
        /// weights.</summary>
        private async Task PopulateDlssNrDanielVersionComboAsync()
        {
            var cmb = this.FindControl<ComboBox>("CmbDlssNrDanielVersion");
            if (cmb == null) return;

            cmb.SelectionChanged -= CmbDlssNrDanielVersion_SelectionChanged;
            cmb.Items.Clear();
            cmb.IsEnabled = false;

            // On Linux, danielblnc's own Windows installer can never pass its HIP-based GPU check
            // under Wine (see context/dlssnr-on-amd-linux-setup.md) — guentra/DLSS-NR-on-AMD-Linux's
            // unofficial fork is used instead, so this combo lists ITS releases there.
            var isLinux = !_platform.IsWindows();
            var populateToken = ++_danielComboPopulateToken;
            List<DlssNrOnAmdRelease> releases;
            try
            {
                releases = isLinux ? await _dlssNrLinuxWrapperService.GetReleasesAsync() : await _dlssNrService.GetReleasesAsync();
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[SetupNr] Could not list {(isLinux ? "bulacha3/DLSS-NR-on-AMD-Linux" : "danielblnc")} releases: {ex.Message}");
                releases = new List<DlssNrOnAmdRelease>();
            }
            // A newer call started while this one awaited — let that one fill the combo.
            if (populateToken != _danielComboPopulateToken) return;
            cmb.Items.Clear();

            if (releases.Count == 0)
            {
                cmb.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtNoOptiDetected", "No version detected"), IsEnabled = false });
                cmb.SelectedIndex = 0;
            }
            else
            {
                // "None" first — the combo is the whole mod control (see PopulateVersionSelectors).
                // Selected when nothing is installed or pending.
                cmb.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtSetupNrModeNone", "None"), Tag = "none" });
                for (int i = 0; i < releases.Count; i++)
                    cmb.Items.Add(BuildVersionItem(releases[i].Version, isBeta: false, isLatest: i == 0));

                string? wanted = _game.PendingDlssNrOnAmdMode != null
                    ? (_game.PendingDlssNrOnAmdVersion ?? releases[0].Version)
                    : _game.IsDlssNrOnAmdInstalled ? _game.DlssNrOnAmdVersion : null;
                int selectedIndex = 0;
                if (!string.IsNullOrEmpty(wanted))
                {
                    for (int i = 0; i < cmb.Items.Count; i++)
                    {
                        if (cmb.Items[i] is ComboBoxItem cbi && string.Equals(cbi.Tag as string, wanted, StringComparison.OrdinalIgnoreCase))
                        {
                            selectedIndex = i;
                            break;
                        }
                    }
                }
                cmb.SelectedIndex = selectedIndex;
                var selectedTag = (cmb.Items[selectedIndex] as ComboBoxItem)?.Tag as string;
                if (!string.IsNullOrEmpty(selectedTag) && selectedTag != "none" && _game.PendingDlssNrOnAmdMode != null)
                    ApplyDlssNrDanielVersionSelection(selectedTag);
            }

            // Same AMD gate as CmbSetupNr (see IsSetupNrGpuAllowed) — this combo is repopulated (and
            // would otherwise unconditionally re-enable itself) every time "daniel-only"/"daniel-and-
            // opti" is (re)selected, including programmatically on window reopen, so the gate has to be
            // re-applied here rather than relying on a one-time check elsewhere.
            var danielVersionGpuOk = IsSetupNrGpuAllowed();
            cmb.IsEnabled = danielVersionGpuOk;
            ToolTip.SetTip(cmb, !danielVersionGpuOk
                ? GetResourceString("TxtSetupNrRequiresAmdTooltip", "danielblnc's mod requires an AMD RDNA 3 or RDNA 4 GPU.")
                : isLinux
                    ? GetResourceString("TxtSetupNrLinuxModTooltip",
                        "On Linux this uses bulacha3's unofficial DLSS-NR-on-AMD-Linux fork (not danielblnc's installer directly), which bridges the mod to a real ROCm runtime so its GPU check can actually pass under Wine/Proton. Credit: danielblnc/DLSS-NR-on-AMD (the mod) and bulacha3/DLSS-NR-on-AMD-Linux (the fork).")
                    : GetResourceString("TxtSetupNrWindowsModTooltip",
                        "danielblnc's DLSS Neural Rendering mod for AMD GPUs. Pick a version to install it; OptiScaler's options stay locked while it is selected, since the two conflict on Windows. \"None\" here removes the mod."));
            cmb.SelectionChanged += CmbDlssNrDanielVersion_SelectionChanged;
            UpdateCheckboxStatesForVersion(this.FindControl<ComboBox>("CmbOptiVersion"));
        }

        /// <summary>danielblnc's mod only targets AMD GPUs — used to lock (not hide) CmbSetupNr and
        /// CmbDlssNrDanielVersion for everyone else, even with experimental features on. Permissive
        /// when detection itself is inconclusive (gpu == null): only a GPU we're sure isn't AMD RDNA
        /// 3/4 locks these, matching how the rest of this window treats an unknown vendor elsewhere
        /// (e.g. ConfigureAdditionalComponents' NVIDIA/fakenvapi check defaults to enabled when
        /// unsure). Narrowed from "any AMD GPU" to RDNA 3/4 specifically — see
        /// GpuSelectionHelper.IsRdna3OrRdna4 for why.</summary>
        private bool IsSetupNrGpuAllowed()
        {
            if (_gpuService == null) return true;
            var gpu = GpuSelectionHelper.GetPreferredGpu(_gpuService, AppServices.Components.Config.DefaultGpuId);
            return gpu == null || GpuSelectionHelper.IsRdna3OrRdna4(gpu);
        }

        private void CmbDlssNrDanielVersion_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            var version = ((sender as ComboBox)?.SelectedItem as ComboBoxItem)?.Tag as string;
            if (string.IsNullOrEmpty(version)) return;

            UpdateCheckboxStatesForVersion(this.FindControl<ComboBox>("CmbOptiVersion"));
            // This combo is the whole mod control. "None" removes/cancels the mod (via the hidden
            // CmbSetupNr's "none" case); a version makes it pending — on Linux installed alone or
            // with OptiScaler depending on OptiScaler's own selection (resolved in
            // ExecuteInstallAsync), on Windows always alone ("daniel-only", OptiScaler locked).
            // Re-picking the installed version changes nothing.
            var newMode = _platform.IsWindows() ? "daniel-only" : AmdNrBridgeService.BridgeMode;
            if (version == "none")
            {
                if (_game.IsDlssNrOnAmdInstalled || _game.PendingDlssNrOnAmdMode != null)
                {
                    _modComboDriving = true;
                    try { SelectCmbSetupNrTag("none"); }
                    finally { _modComboDriving = false; }
                }
                return;
            }
            if (_game.IsDlssNrOnAmdInstalled && _game.PendingDlssNrOnAmdMode == null &&
                string.Equals(version, _game.DlssNrOnAmdVersion, StringComparison.OrdinalIgnoreCase))
                return;
            _game.PendingDlssNrOnAmdVersion = version;
            if (_game.PendingDlssNrOnAmdMode == null)
            {
                if (_game.IsDlssNrOnAmdInstalled)
                    _game.PendingDlssNrOnAmdMode = _platform.IsWindows() ? (_game.InstalledDlssNrOnAmdMode ?? newMode) : newMode;
                else
                {
                    _modComboDriving = true;
                    try { SelectCmbSetupNrTag(newMode); }
                    finally { _modComboDriving = false; }
                }
            }
            ApplyDlssNrDanielVersionSelection(version);
            UpdateStatus();
        }

        private void ApplyDlssNrDanielVersionSelection(string version)
        {
            _game.PendingDlssNrOnAmdVersion = version;
            UpdateDanielGuiInstallerInfo();
            if (!_platform.IsWindows())
            {
                SafeFireAndForget.Run(() => _dlssNrLinuxWrapperService.DownloadAsync(version).ContinueWith(t =>
                {
                    if (t.IsFaulted)
                        DebugWindow.Log($"[SetupNr] Background download of the Linux fork v{version} failed: {t.Exception?.GetBaseException().Message}");
                }, TaskScheduler.Default), context: nameof(ApplyDlssNrDanielVersionSelection));
                return;
            }
            SafeFireAndForget.Run(() => _dlssNrService.DownloadAsync(version).ContinueWith(t =>
            {
                if (t.IsFaulted)
                    DebugWindow.Log($"[SetupNr] Background download of danielblnc v{version} failed: {t.Exception?.GetBaseException().Message}");
            }, TaskScheduler.Default), context: nameof(ApplyDlssNrDanielVersionSelection));
        }
    }
}
