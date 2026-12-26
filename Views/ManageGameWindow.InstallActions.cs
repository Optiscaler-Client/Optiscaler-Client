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
        private void CmbOptiVersion_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            var cmb = sender as ComboBox;
            UpdateCheckboxStatesForVersion(cmb);

            // Only configure additional components if not a beta version
            var selectedTag = (cmb?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            bool isBeta = !string.IsNullOrEmpty(selectedTag) && _betaVersions.Contains(selectedTag);
            bool isNightly = !string.IsNullOrEmpty(selectedTag) && _nightlyVersions.Contains(selectedTag);

            if (!isBeta && !isNightly)
            {
                ConfigureAdditionalComponents();
            }

            // Mutual exclusivity: OptiScaler and HelixSR cannot both be selected at once.
            // Selecting a real OptiScaler version clears any HelixSR selection.
            if (!string.IsNullOrEmpty(selectedTag) && !selectedTag.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                ResetHelixSRSelection();
            }

            UpdateInstallButtonsForSwapState();
            RefreshInstallActionAvailability();
        }

        /// <summary>
        /// Implements the DLL-swap feature's button-state matrix (see context/plans/fsr4_dll_swap_plan.md §3):
        /// Opti=none &amp; Extras=none → nothing selected to install, buttons disabled (defense #1 —
        /// defense #2 is the guard at the top of ExecuteInstallAsync/ExecuteDllSwapAsync in case
        /// these ever get clicked anyway). Opti=none &amp; Extras=version → swap-only mode, buttons
        /// relabeled to Auto/Manual-Swap DLL. Any real Opti version selected → normal install labels,
        /// left to UpdateStatus (Install vs. Update/Reinstall depending on IsOptiscalerInstalled).
        /// </summary>
        private void UpdateInstallButtonsForSwapState()
        {
            var btnInstall = this.FindControl<Button>("BtnInstall");
            var btnInstallManual = this.FindControl<Button>("BtnInstallManual");
            var pnlNothingToInstall = this.FindControl<Border>("PnlNothingToInstallInfo");
            if (btnInstall == null || btnInstallManual == null) return;

            // Same reasoning as the identical guard in RefreshInstallActionAvailability: this method is
            // also called directly from every OptiVersion/Extras combo-change handler, not just through
            // UpdateStatus, and it derives Auto/Manual's IsEnabled/content from those two combos —
            // completely irrelevant while daniel-only is pending/installed (OptiScaler is locked out
            // entirely then), and would otherwise wrongly grey out or relabel the two Setup NR install
            // buttons. Defer to UpdateStatus's daniel-only block for their content/visibility instead.
            // Windows only: on Linux the mod runs alongside OptiScaler, so nothing is locked.
            bool danielModOnlyInstalled = _platform.IsWindows() && _game.IsDlssNrOnAmdInstalled && _game.InstalledDlssNrOnAmdMode == "daniel-only";
            bool danielOnlyPending = _platform.IsWindows() && !danielModOnlyInstalled && _game.PendingDlssNrOnAmdMode == "daniel-only";
            if (danielModOnlyInstalled || danielOnlyPending) return;

            var cmbOptiVersion = this.FindControl<ComboBox>("CmbOptiVersion");
            var cmbExtrasVersion = this.FindControl<ComboBox>("CmbExtrasVersion");
            var cmbHelixSRVersion = this.FindControl<ComboBox>("CmbHelixSRVersion");

            // This is the resync point called after every install/uninstall/swap completes (via
            // UpdateStatus) as well as on every combo change — ExecuteInstallAsync disables the
            // combo before its "extracting and installing" step but only re-enables it in the
            // download-phase finally blocks, not after that final step, so this is what actually
            // clears it back to usable once the operation is done.
            if (cmbOptiVersion != null) cmbOptiVersion.IsEnabled = true;
            var optiTag = (cmbOptiVersion?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            var extrasTag = (cmbExtrasVersion?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            var helixTag = (cmbHelixSRVersion?.SelectedItem as ComboBoxItem)?.Tag?.ToString();

            bool optiIsNone = string.Equals(optiTag, "none", StringComparison.OrdinalIgnoreCase);
            bool extrasIsNone = string.IsNullOrEmpty(extrasTag) || string.Equals(extrasTag, "none", StringComparison.OrdinalIgnoreCase);
            bool helixSelected = !string.IsNullOrEmpty(helixTag) && !helixTag.Equals("none", StringComparison.OrdinalIgnoreCase);
            // The NR mod is a third thing to install (Experimental Features only): on Linux, with
            // OptiScaler at "None" it goes in on its own, with or without an FSR 4 Swap.
            bool modSelected = AppServices.Components.Config.ShowExperimentalFeatures &&
                !_platform.IsWindows() && !string.IsNullOrEmpty(_game.PendingDlssNrOnAmdMode);
            // DLSS FG for RTX 20/30 (Experimental, Windows) is the same kind of third thing: with
            // OptiScaler and FSR 4 Swap at "None" it goes in on its own.
            bool dlssgSm86Pending = HasDlssgSm86PendingInstall();
            bool nothingToInstall = optiIsNone && extrasIsNone && !modSelected && !dlssgSm86Pending && !helixSelected;
            if (pnlNothingToInstall != null) pnlNothingToInstall.IsVisible = nothingToInstall;

            if (!optiIsNone || modSelected || helixSelected)
            {
                // Normal install mode. Recompute the label instead of assuming UpdateStatus already
                // set it — this method is also called live on every combo change (not just window
                // load), so switching CmbOptiVersion away from "None" must overwrite whatever
                // swap-mode label a previous pass left behind (e.g. "Auto-Swap DLL").
                btnInstall.IsEnabled = true;
                btnInstallManual.IsEnabled = true;
                if (_game.IsOptiscalerInstalled && !optiIsNone)
                {
                    btnInstall.Content = GetResourceString("TxtUpdateOpti", "↑ Auto Update / Reinstall");
                    btnInstallManual.Content = GetResourceString("TxtUpdateOptiManual", "↑ Manual Update / Reinstall");
                }
                else
                {
                    btnInstall.Content = GetResourceString("TxtInstallOpti", "✦ Auto Install");
                    btnInstallManual.Content = GetResourceString("TxtBtnManualInstall", "✦ Manual Install");
                }
                return;
            }

            if (extrasIsNone && dlssgSm86Pending)
            {
                btnInstall.IsEnabled = true;
                btnInstallManual.IsEnabled = true;
                btnInstall.Content = _game.IsDlssgSm86Installed
                    ? GetResourceString("TxtUpdateOpti", "↑ Auto Update / Reinstall")
                    : GetResourceString("TxtInstallOpti", "✦ Auto Install");
                btnInstallManual.Content = _game.IsDlssgSm86Installed
                    ? GetResourceString("TxtUpdateOptiManual", "↑ Manual Update / Reinstall")
                    : GetResourceString("TxtBtnManualInstall", "✦ Manual Install");
            }
            else if (extrasIsNone)
            {
                // Nothing selected to install at all — grey out (defense #1) and show the info panel.
                btnInstall.IsEnabled = false;
                btnInstallManual.IsEnabled = false;
                btnInstall.Content = GetResourceString("TxtInstallOpti", "✦ Auto Install");
                btnInstallManual.Content = GetResourceString("TxtBtnManualInstall", "✦ Manual Install");
            }
            else
            {
                // Opti=None + a FSR 4 Swap version selected → swap-only mode.
                btnInstall.IsEnabled = true;
                btnInstallManual.IsEnabled = true;
                btnInstall.Content = GetResourceString("TxtBtnAutoSwapDll", "✦ Auto-Swap DLL");
                btnInstallManual.Content = GetResourceString("TxtBtnManualSwapDll", "✦ Manual-Swap DLL");
            }
        }

        /// <summary>
        /// The six "hard" combo selections whose default pre-selection does NOT necessarily reflect
        /// what's actually installed for this game (e.g. CmbOptiVersion may default to "latest in
        /// channel" even when an older version is what's really on disk) — so eligibility for
        /// "Update config only" compares these against a session baseline (captured in
        /// CaptureConfigOnlyBaseline, right after the window last reflected a real install) instead of
        /// against the manifest. ExtrasVersion is normalized to null for "none"/empty.
        /// </summary>
        private sealed record HardInstallSelection(string OptiscalerVersion, string InjectionMethod,
            bool InstallFakenvapi, bool InstallNukemFG, bool InstallOptiPatcher, string? ExtrasVersion);

        /// <summary>Session baseline for HardInstallSelection — see CaptureConfigOnlyBaseline.</summary>
        private HardInstallSelection? _installedHardSelectionBaseline;

        private const string InstallActionSentinelTag = "sentinel";

        private const string InstallActionReinstallTag = "reinstall";

        private const string InstallActionUpdateConfigTag = "update_config";

        /// <summary>Null when in DLL-swap-only mode (CmbOptiVersion = "none") — not a real install.</summary>
        private HardInstallSelection? ReadCurrentHardInstallSelection()
        {
            var optiscalerVersion = (this.FindControl<ComboBox>("CmbOptiVersion")?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            if (string.IsNullOrEmpty(optiscalerVersion) || optiscalerVersion.Equals("none", StringComparison.OrdinalIgnoreCase))
                return null;

            var injectionMethod = (this.FindControl<ComboBox>("CmbInjectionMethod")?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "dxgi.dll";

            var fakenvapiTag = (this.FindControl<ComboBox>("CmbFakenvapiVersion")?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            bool installFakenvapi = !string.IsNullOrEmpty(fakenvapiTag) &&
                !fakenvapiTag.Equals("none", StringComparison.OrdinalIgnoreCase) && fakenvapiTag != "__manage__";

            var nukemTag = (this.FindControl<ComboBox>("CmbNukemFGVersion")?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            bool installNukemFG = !string.IsNullOrEmpty(nukemTag) &&
                !nukemTag.Equals("none", StringComparison.OrdinalIgnoreCase) && nukemTag != "__manage__";

            var optiPatcherTag = (this.FindControl<ComboBox>("CmbOptiPatcherVersion")?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            bool installOptiPatcher = !string.IsNullOrEmpty(optiPatcherTag) &&
                !optiPatcherTag.Equals("none", StringComparison.OrdinalIgnoreCase);

            var extrasTag = (this.FindControl<ComboBox>("CmbExtrasVersion")?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            var normalizedExtras = string.IsNullOrEmpty(extrasTag) || extrasTag.Equals("none", StringComparison.OrdinalIgnoreCase)
                ? null : extrasTag;

            // RenoDX (CmbRenodxVersion) deliberately isn't part of this record: the combo only ever
            // rests on "Auto" (or the one specific cached file, which resolves to the same addon
            // Auto would anyway) — there's no real "changed selection" for it to miss the way there
            // is for a multi-version combo, so comparing it here would never contribute anything.

            return new HardInstallSelection(optiscalerVersion, injectionMethod, installFakenvapi, installNukemFG,
                installOptiPatcher, normalizedExtras);
        }

        /// <summary>
        /// Snapshots the six HardInstallSelection combos as "what's actually installed right now" —
        /// call this only from UpdateStatus (window load, and right after a real install/uninstall/swap
        /// completes), never from a combo's own SelectionChanged, or the baseline would always equal
        /// the current selection and defeat the whole point.
        /// </summary>
        private void CaptureConfigOnlyBaseline()
        {
            _installedHardSelectionBaseline = _game.IsOptiscalerInstalled ? ReadCurrentHardInstallSelection() : null;
            _installedSoftSelectionBaseline = _installedHardSelectionBaseline != null
                ? ReadCurrentSoftInstallSelection(_installedHardSelectionBaseline.OptiscalerVersion)
                : null;
        }

        /// <summary>
        /// The five config-only-patchable fields (Profile, Upscaling Quality, Output Upscaler, Frame
        /// Generation, Spoofing), plus the two real components a Frame Generation change can newly
        /// require (Streamline, DLSS Enabler — both need actual files on disk, not just an INI patch).
        /// Compared against a session baseline (_installedSoftSelectionBaseline),
        /// NOT the manifest — see CanApplyConfigOnly's remarks for why: AppliedAtUtc on these settings
        /// isn't persisted across app restarts, so on a fresh window open they can get silently reset to
        /// config defaults by Setup*Selector, which would almost never match the manifest's real values.
        /// </summary>
        private sealed record SoftInstallSelection(string? ProfileName, string? UpscalingQualityPreset,
            double? UpscalingQualityRatio, string? OutputUpscalerBackend, string? FrameGenRoute,
            string? FrameGenOutput, string? FrameGenMfgMode, bool InstallStreamline, bool InstallDlssEnabler,
            bool InstallXeFGUnlock, string SpoofingValue);

        private SoftInstallSelection ReadCurrentSoftInstallSelection(string optiscalerVersion)
        {
            var profileName = (this.FindControl<ComboBox>("CmbProfile")?.SelectedItem as ComboBoxItem)?.Tag is OptiScalerProfile profile
                ? profile.Name : null;

            var spoofingValue = (this.FindControl<ComboBox>("CmbSpoofing")?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "auto";

            var qualitySettings = _game.UpscalingQualitySettings;
            var qualityEnabled = qualitySettings != null && qualitySettings.Preset != UpscalingQualityPreset.GameControlled;
            var upscalingQualityPreset = qualitySettings?.Preset.ToString();
            double? upscalingQualityRatio = qualityEnabled ? qualitySettings!.Ratio : null;
            var outputUpscalerBackend = _game.OutputUpscalerSettings?.Backend.ToString();
            var frameGenRoute = _game.FrameGenerationSettings?.Route.ToString();
            var frameGenOutput = _game.FrameGenerationSettings?.Output.ToString();
            var frameGenMfgMode = _game.FrameGenerationSettings?.MultiFrameMode.ToString();

            var componentService = AppServices.Components;
            var fgConfigService = AppServices.FrameGeneration;
            var gpu = GpuSelectionHelper.GetPreferredGpu(_gpuService, componentService.Config.DefaultGpuId);
            bool installStreamline = _game.FrameGenerationSettings != null &&
                _game.FrameGenerationSettings.Route != FrameGenerationRoute.Disabled &&
                fgConfigService.RequiresStreamline(_game.FrameGenerationSettings, fgConfigService.DetectCapabilities(_game, gpu), optiscalerVersion);
            bool installDlssEnabler = _game.FrameGenerationSettings?.Route != FrameGenerationRoute.Disabled &&
                _game.FrameGenerationSettings?.Output == FrameGenerationOutput.DlssG &&
                _game.FrameGenerationSettings?.NvngxReplacement is FrameGenerationNvngxReplacement.Arturs or FrameGenerationNvngxReplacement.Combo;
            bool installXeFGUnlock = _game.FrameGenerationSettings?.Output == FrameGenerationOutput.XeFg;

            return new SoftInstallSelection(profileName, upscalingQualityPreset, upscalingQualityRatio,
                outputUpscalerBackend, frameGenRoute, frameGenOutput, frameGenMfgMode, installStreamline, installDlssEnabler,
                installXeFGUnlock, spoofingValue);
        }

        /// <summary>Session baseline for SoftInstallSelection — see CaptureConfigOnlyBaseline.</summary>
        private SoftInstallSelection? _installedSoftSelectionBaseline;

        /// <summary>
        /// True when Profile/Upscaling Quality/Output Upscaler/Frame Generation/Spoofing actually
        /// changed since the session baseline, and nothing else did — so a full reinstall would just
        /// redo work already on disk. Three things must hold: the six HardInstallSelection combos still
        /// match _installedHardSelectionBaseline; the Streamline/DLSS Enabler/XeFGUnlock requirements
        /// (real components, not narrow INI patches) still match what the baseline had, so a Frame
        /// Generation change that newly needs one of them forces a full reinstall instead; and at
        /// least one of the five config-only fields actually differs from _installedSoftSelectionBaseline
        /// — if nothing changed at all, there's nothing to offer, and the button must behave like a
        /// normal Install/Reinstall.
        /// </summary>
        private bool ComputeConfigOnlyEligible()
        {
            if (_installedHardSelectionBaseline == null || _installedSoftSelectionBaseline == null) return false;
            if (HasDlssgSm86PendingChange()) return false; // "Update config only" doesn't touch DLSS FG

            var currentHard = ReadCurrentHardInstallSelection();
            if (currentHard == null || currentHard != _installedHardSelectionBaseline) return false;

            var currentSoft = ReadCurrentSoftInstallSelection(currentHard.OptiscalerVersion);
            var baseline = _installedSoftSelectionBaseline;

            if (currentSoft.InstallStreamline != baseline.InstallStreamline
                || currentSoft.InstallDlssEnabler != baseline.InstallDlssEnabler
                || currentSoft.InstallXeFGUnlock != baseline.InstallXeFGUnlock)
                return false;

            bool anythingChanged =
                !string.Equals(currentSoft.ProfileName, baseline.ProfileName, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(currentSoft.UpscalingQualityPreset, baseline.UpscalingQualityPreset, StringComparison.OrdinalIgnoreCase)
                || currentSoft.UpscalingQualityRatio != baseline.UpscalingQualityRatio
                || !string.Equals(currentSoft.OutputUpscalerBackend, baseline.OutputUpscalerBackend, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(currentSoft.FrameGenRoute, baseline.FrameGenRoute, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(currentSoft.FrameGenOutput, baseline.FrameGenOutput, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(currentSoft.FrameGenMfgMode, baseline.FrameGenMfgMode, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(currentSoft.SpoofingValue, baseline.SpoofingValue, StringComparison.OrdinalIgnoreCase);

            if (!anythingChanged) return false;

            return AppServices.Installations.CanApplyConfigOnly(_game);
        }

        private void PopulateInstallActionCombos()
        {
            PopulateInstallActionCombo(this.FindControl<ComboBox>("CmbInstallAction"),
                GetResourceString("TxtUpdateOpti", "↑ Auto Update / Reinstall"));
            PopulateInstallActionCombo(this.FindControl<ComboBox>("CmbInstallActionManual"),
                GetResourceString("TxtUpdateOptiManual", "↑ Manual Update / Reinstall"));
        }

        private void PopulateInstallActionCombo(ComboBox? combo, string sentinelLabel)
        {
            if (combo == null || combo.Items.Count > 0) return;

            // No sentinel item — the label is shown via PlaceholderText (XAML) when nothing
            // is selected (SelectedIndex = -1). The two real action items follow directly.
            // Plain ComboBoxItems (no ActionOption class / badge) so they read as normal
            // options rather than styled "action buttons".
            combo.Items.Add(new ComboBoxItem
            {
                Content = GetResourceString("TxtReinstallMenuOption", "↻ Reinstall"),
                Tag = InstallActionReinstallTag
            });
            combo.Items.Add(new ComboBoxItem
            {
                Content = GetResourceString("TxtUpdateConfigOnly", "⚙ Update config only"),
                Tag = InstallActionUpdateConfigTag
            });
            combo.SelectedIndex = -1;
        }

        /// <summary>
        /// Swaps BtnInstall/BtnInstallManual for CmbInstallAction/CmbInstallActionManual (and back)
        /// depending on eligibility. Called after every Profile/Upscaling Quality/Output
        /// Upscaler/Frame Generation/Spoofing staging change, plus the OptiScaler-version and Extras
        /// combos (the two "hard" selectors that already had a SelectionChanged hook). The combo handlers recheck
        /// eligibility themselves before applying anything, so this being stale (e.g. from touching
        /// Fakenvapi/NukemFG/OptiPatcher/Injection Method, which aren't hooked here) can never cause a
        /// wrong partial update — worst case it shows an error and points at Reinstall instead.
        /// </summary>
        private void RefreshInstallActionAvailability()
        {
            // danielblnc's mod-only mode has its own Install/Uninstall button state (single collapsed
            // "Install" button while pending, hidden entirely once installed — see UpdateStatus). This
            // function is also called on its own after the window's combos repopulate (e.g.
            // PopulateVersionSelectors), which used to run after UpdateStatus's daniel-only override
            // and re-split the collapsed button back into Auto/Manual. Bail out here instead so every
            // caller defers to UpdateStatus's daniel-only handling regardless of call order.
            // Windows only: on Linux the mod runs alongside OptiScaler, so nothing is locked.
            bool danielModOnlyInstalled = _platform.IsWindows() && _game.IsDlssNrOnAmdInstalled && _game.InstalledDlssNrOnAmdMode == "daniel-only";
            bool danielOnlyPending = _platform.IsWindows() && !danielModOnlyInstalled && _game.PendingDlssNrOnAmdMode == "daniel-only";
            if (danielModOnlyInstalled || danielOnlyPending) return;

            var btnInstall = this.FindControl<Button>("BtnInstall");
            var btnInstallManual = this.FindControl<Button>("BtnInstallManual");
            var cmbInstallAction = this.FindControl<ComboBox>("CmbInstallAction");
            var cmbInstallActionManual = this.FindControl<ComboBox>("CmbInstallActionManual");

            var eligible = ComputeConfigOnlyEligible();

            if (btnInstall != null) btnInstall.IsVisible = !eligible;
            if (btnInstallManual != null) btnInstallManual.IsVisible = !eligible;

            if (cmbInstallAction != null)
            {
                cmbInstallAction.IsVisible = eligible;
                if (eligible) cmbInstallAction.SelectedIndex = -1;
            }
            if (cmbInstallActionManual != null)
            {
                cmbInstallActionManual.IsVisible = eligible;
                if (eligible) cmbInstallActionManual.SelectedIndex = -1;
            }
        }

        private async void CmbInstallAction_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (sender is not ComboBox combo || combo.SelectedItem is not ComboBoxItem item) return;
                await HandleInstallActionSelectionAsync(combo, item.Tag as string, isManualMode: false);
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(CmbInstallAction_SelectionChanged));
            }
        }

        private async void CmbInstallActionManual_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            try
            {
                if (sender is not ComboBox combo || combo.SelectedItem is not ComboBoxItem item) return;
                await HandleInstallActionSelectionAsync(combo, item.Tag as string, isManualMode: true);
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(CmbInstallActionManual_SelectionChanged));
            }
        }

        private async Task HandleInstallActionSelectionAsync(ComboBox combo, string? tag, bool isManualMode)
        {
            if (tag != InstallActionReinstallTag && tag != InstallActionUpdateConfigTag)
                return; // the sentinel placeholder itself — not a real choice

            // Snap back to the placeholder immediately so the combo doesn't sit showing "Reinstall" or
            // "Update config only" as if that were now the persisted selection while the action runs.
            combo.SelectedIndex = -1;
            combo.IsEnabled = false;
            try
            {
                if (tag == InstallActionReinstallTag)
                {
                    try { await ExecuteInstallAsync(isManualMode); }
                    catch (Exception ex) { DebugWindow.Log($"[ManageGame] Install failed: {ex.Message}"); }
                }
                else
                {
                    await ExecuteConfigOnlyUpdateAsync();
                }
            }
            finally
            {
                combo.IsEnabled = true;
            }
        }

        private async Task ExecuteConfigOnlyUpdateAsync()
        {
            if (!ComputeConfigOnlyEligible())
            {
                RefreshInstallActionAvailability();
                await ShowToastAsync(GetResourceString("TxtConfigOnlyNoLongerAvailable",
                    "Something else changed — use Install/Reinstall instead."));
                return;
            }

            try
            {
                var installService = AppServices.Installations;
                var componentService = AppServices.Components;
                var gpu = GpuSelectionHelper.GetPreferredGpu(_gpuService, componentService.Config.DefaultGpuId);

                var cmbProfile = this.FindControl<ComboBox>("CmbProfile");
                if (cmbProfile?.SelectedItem is ComboBoxItem profileItem && profileItem.Tag is OptiScalerProfile profile)
                    await Task.Run(() => installService.ApplyProfileSettings(_game, profile));

                if (_game.FrameGenerationSettings != null)
                    await Task.Run(() => installService.ApplyFrameGenerationSettings(_game, gpu: gpu));
                if (_game.UpscalingQualitySettings != null)
                    await Task.Run(() => installService.ApplyUpscalingQualitySettings(_game));
                if (_game.OutputUpscalerSettings != null)
                    await Task.Run(() => installService.ApplyOutputUpscalerSettings(_game));

                var spoofingValue = (this.FindControl<ComboBox>("CmbSpoofing")?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "auto";
                await Task.Run(() => installService.ApplySpoofingSettings(_game, spoofingValue));

                // The layers above may have undone AMD-NR-bridge's values (e.g. Dx12Upscaler).
                await ApplyAmdNrBridgeAfterIniWriteAsync(installService.DetermineInstallDirectory(_game) ?? _game.InstallPath);

                NeedsScan = true;
                UpdateStatus();
                SafeFireAndForget.Run(() => ShowToastAsync(GetResourceString("TxtConfigOnlyUpdateApplied", "Configuration updated.")), context: nameof(ExecuteConfigOnlyUpdateAsync));
                await ConfirmDialog.VerifyIniAfterInstallAsync(this, installService.DetermineInstallDirectory(_game) ?? _game.InstallPath);
            }
            catch (Exception ex)
            {
                await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                    $"{GetResourceString("TxtConfigOnlyUpdateError", "Could not update the configuration:")}\n{UserErrorFormatter.Describe(ex)}")
                    .ShowDialog<object>(this);
            }
        }

        private void ConfigureAdditionalComponents()
        {
            var componentService = AppServices.Components;
            GpuInfo? gpu = null;
            if (_gpuService != null)
            {
                gpu = GpuSelectionHelper.GetPreferredGpu(_gpuService, componentService.Config.DefaultGpuId);
            }
            var cmbFakenvapi = this.FindControl<ComboBox>("CmbFakenvapiVersion");
            var cmbNukemFG = this.FindControl<ComboBox>("CmbNukemFGVersion");

            // Do not re-enable these controls when the selected OptiScaler version already
            // bundles fakenvapi and nukemfg (>= 0.9). UpdateCheckboxStatesForVersion owns
            // the disabled state for those versions.
            var cmbOptiVersion = this.FindControl<ComboBox>("CmbOptiVersion");
            var selectedOptiTag = (cmbOptiVersion?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            if (IsVersionGreaterOrEqual(selectedOptiTag, 0, 9) ||
                string.Equals(selectedOptiTag, "none", StringComparison.OrdinalIgnoreCase))
                return;

            if (gpu != null && gpu.Vendor == GpuVendor.NVIDIA)
            {
                if (cmbFakenvapi != null)
                {
                    cmbFakenvapi.IsEnabled = false;
                    cmbFakenvapi.SelectedIndex = 0; // Reset to "None"
                    ToolTip.SetTip(cmbFakenvapi, "Fakenvapi is not required for NVIDIA GPUs");
                }
            }
            else
            {
                if (cmbFakenvapi != null)
                {
                    cmbFakenvapi.IsEnabled = true;
                    ToolTip.SetTip(cmbFakenvapi, "Required for AMD/Intel GPUs to enable DLSS FG with Nukem mod");
                }
            }

            if (cmbNukemFG != null) cmbNukemFG.IsEnabled = true;
        }
    }
}
