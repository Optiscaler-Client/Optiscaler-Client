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
        /// <summary>
        /// Resolves the cache key RenoDX uses for this game: the compatibility-list wiki's own game
        /// name if there's a fuzzy match, otherwise the local Game.Name as-is — so a manually-added
        /// addon (for a game the wiki doesn't list) still has something stable to key off of. See
        /// RenodxModsService.TryGetForGame / ComponentManagementService.GetRenodxCachePath.
        /// </summary>
        private string ResolveRenodxGameKey()
        {
            return _viewServices.RenodxMods.TryGetForGame(_game.Name, out var entry) && entry != null
                ? entry.GameName
                : _game.Name;
        }

        /// <summary>
        /// Populates CmbRenodxVersion with: "None" (default — never tries to fetch/install
        /// anything), "Auto" (resolves the addon automatically at install time, see
        /// ExecuteInstallAsync), the specific addon already cached for this game (only if one
        /// exists), and "Add addon…" (opens CacheManagementWindow's "renodx" section). Defaulting to
        /// "None" rather than "Auto" is deliberate — this is opt-in, so clicking Install should
        /// never attempt a network fetch the user didn't ask for. Experimental — only called when
        /// Config.ShowExperimentalFeatures is on (see PopulateVersionSelectors).
        /// </summary>
        private void PopulateRenodxComboBox(ComponentManagementService componentService)
        {
            var cmb = this.FindControl<ComboBox>("CmbRenodxVersion");
            if (cmb == null) return;

            RebuildRenodxItems(cmb, componentService);

            // PopulateVersionSelectors (and so this method) runs twice per window open — once
            // synchronously from cache, once again after the update check — so guard against
            // attaching a second handler on the second call. Without this, the handler fires
            // twice per real selection (harmless on its own), but worse: RebuildRenodxItems'
            // intermediate SelectedIndex assignments during that second call would already fire
            // the first handler and persist a transient value before the real one is restored
            // (fixed below too, but this guard is the other half — belt and suspenders).
            if (_renodxHandlerAttached) return;
            _renodxHandlerAttached = true;

            cmb.SelectionChanged += async (s, e) =>
            {
                if (cmb.SelectedItem is ComboBoxItem item && item.Tag?.ToString() == "__manage__")
                {
                    cmb.SelectedIndex = 0;
                    var cacheWindow = new CacheManagementWindow("renodx");
                    await cacheWindow.ShowDialog(this);
                    // Addons added/removed while the dialog was open (including a fresh auto-download,
                    // which also goes through the same cache) wouldn't otherwise show up until the
                    // whole Manage Game window was reopened. Rebuild items only here (not via
                    // PopulateRenodxComboBox) so this handler isn't re-registered on every reopen.
                    RebuildRenodxItems(cmb, componentService);
                }
                else if (cmb.SelectedItem is ComboBoxItem realItem)
                {
                    // Remembers the last real choice (None/Auto/a specific cached addon) so it's
                    // pre-selected again next time any Manage Game window opens — matches how
                    // Fakenvapi/NukemFG/OptiPatcher persist via Config.DefaultXVersion instead of
                    // always resetting to "None".
                    componentService.Config.DefaultRenodxVersion = realItem.Tag?.ToString();
                    componentService.SaveConfiguration();
                }
            };
        }

        private void RebuildRenodxItems(ComboBox cmb, ComponentManagementService componentService)
        {
            // Read BEFORE touching Items/SelectedIndex below — those assignments fire
            // SelectionChanged synchronously on whatever handler is already attached, which would
            // otherwise persist a transient "None" as the new "last selection" and clobber the
            // real saved value out from under this read (see the comment in PopulateRenodxComboBox).
            var savedRenodx = componentService.Config.DefaultRenodxVersion;

            cmb.Items.Clear();
            cmb.Items.Add(new ComboBoxItem { Content = "None", Tag = "none", Classes = { "SentinelOption" } });
            cmb.Items.Add(new ComboBoxItem { Content = "Auto", Tag = "auto", Classes = { "SentinelOption" } });

            var gameKey = ResolveRenodxGameKey();
            var cachedPath = componentService.GetCachedRenodxAddonPath(gameKey);
            if (!string.IsNullOrEmpty(cachedPath))
                cmb.Items.Add(new ComboBoxItem { Content = System.IO.Path.GetFileName(cachedPath), Tag = cachedPath });

            cmb.Items.Add(ComboActionItemHelper.Build(this, "Add addon…", "__manage__"));

            // Single assignment at the end (instead of "0, then maybe overwrite") so any already-
            // attached handler observes the final, correct value if it fires at all.
            var targetIndex = 0; // None, default
            if (!string.IsNullOrEmpty(savedRenodx) && !savedRenodx.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 1; i < cmb.Items.Count; i++)
                {
                    if ((cmb.Items[i] as ComboBoxItem)?.Tag?.ToString() == savedRenodx)
                    {
                        targetIndex = i;
                        break;
                    }
                }
            }
            cmb.SelectedIndex = targetIndex;
        }

        private bool _antiCheatFound;

        private async void CheckIfAntiCheat()
        {
            try
            {
                var installPath = _game?.InstallPath;
                _antiCheatFound = await Task.Run(() => AntiCheatHelper.IsPresent(installPath));
                var anticheatPanel = this.FindControl<Border>("EasyAntiCheat");

                if (anticheatPanel != null)
                {
                    anticheatPanel.IsVisible = _antiCheatFound;
                    anticheatPanel.IsEnabled = _antiCheatFound;
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(CheckIfAntiCheat));
            }
        }

        /// <summary>True when there's no anti-cheat, or the user explicitly accepted the ban risk.</summary>
        private async Task<bool> ConfirmAntiCheatRiskAsync()
        {
            if (!_antiCheatFound) return true;
            var msg = string.Format(GetResourceString("TxtAntiCheatConfirmMsg",
                "{0} uses anti-cheat protection.\n\nInjecting OptiScaler or swapping DLLs can get your account banned in online modes. Only continue if you play offline or the game officially allows it.\n\nInstall anyway?"), _game.Name);
            return await new ConfirmDialog(this, GetResourceString("TxtAntiCheatTitle", "Anti-cheat detected"), msg,
                confirmText: GetResourceString("TxtAntiCheatInstallAnyway", "Install anyway")).ShowDialog<bool>(this);
        }

        private void UpdateCheckboxStatesForVersion(ComboBox? cmb)
        {
            if (cmb == null) return;

            var selectedTag = (cmb?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            bool isBeta = !string.IsNullOrEmpty(selectedTag) && _betaVersions.Contains(selectedTag);
            bool isNightly = !string.IsNullOrEmpty(selectedTag) && _nightlyVersions.Contains(selectedTag);
            bool isNone = string.Equals(selectedTag, "none", StringComparison.OrdinalIgnoreCase);

            // Stable/Beta 0.9+ bundle both components. Nightly resolves Fakenvapi automatically
            // per game when fakenvapi.dll is absent, so its manual selector remains disabled.
            // "None" means no OptiScaler install at all, so neither component applies either.
            bool includedInPackage = !isNightly && IsVersionGreaterOrEqual(selectedTag, 0, 9);
            bool disableFakenvapi = isNightly || includedInPackage || isNone;
            bool disableNukemFG = isNightly || includedInPackage || isNone;

            UpdateLockedOptionsForNoneSelection(isNone);

            var cmbFakenvapi = this.FindControl<ComboBox>("CmbFakenvapiVersion");
            var cmbNukemFG = this.FindControl<ComboBox>("CmbNukemFGVersion");
            var fakenvapiPanel = this.FindControl<StackPanel>("PanelFakenvapiVersion");
            var nukemFGPanel = this.FindControl<StackPanel>("PanelNukemFGVersion");
            var swapOnlyHintPanel = this.FindControl<Border>("PanelFsr4SwapOnlyHint");
            var moddedWarningPanel = this.FindControl<Border>("PanelModdedWarning");

            // Since OptiScaler 0.9 these components are included in the package; Nightly
            // obtains Fakenvapi automatically when it is required. Hide both manual selectors
            // instead of leaving disabled controls that take up space.
            if (fakenvapiPanel != null) fakenvapiPanel.IsVisible = !disableFakenvapi;
            if (nukemFGPanel != null) nukemFGPanel.IsVisible = !disableNukemFG;
            UpdateOptionsLayout(disableFakenvapi && disableNukemFG);

            // The "swap FSR 4 without OptiScaler" hint only makes sense while a real OptiScaler release
            // is picked (with "None" the user is already in swap-only mode) — while the "Modded"
            // channel is selected, show the unofficial-build risk warning instead. Neither
            // applies while danielblnc's mod-only mode is pending/installed: OptiScaler itself is
            // locked out entirely then, so whatever CmbOptiVersion happens to still have selected
            // (e.g. a leftover Stable/Beta pick, or just PopulateOptiVersionCombo running again on a
            // window reopen — see CmbSetupNr_SelectionChanged's own explicit hide, which this call can
            // otherwise re-undo since it isn't gated on the same real-value-change guard) is moot.
            bool danielModOnlyInstalledForPanels = _game.IsDlssNrOnAmdInstalled && _game.InstalledDlssNrOnAmdMode == "daniel-only";
            bool danielOnlyPendingForPanels = !danielModOnlyInstalledForPanels && _game.PendingDlssNrOnAmdMode == "daniel-only";
            bool danielOnlyActive = danielModOnlyInstalledForPanels || danielOnlyPendingForPanels;
            // "Mod + OptiScaler" shows the AMD-NR-bridge notes (FSR upscaler, FG limits) instead.
            bool bridgeModeActive = !danielOnlyActive && IsAmdNrBridgeModeActive();
            // A "Mod + OptiScaler" install made with the discontinued MatheusGViana wrapper build:
            // the same panel explains that reinstalling moves it to the official build + bridge.
            if (this.FindControl<TextBlock>("TxtAmdNrBridgeInfo") is { } bridgeInfo)
                bridgeInfo.Text = IsLegacyWrapperInstall()
                    ? GetResourceString("TxtSetupNrLegacyWrapperInfo", "This game uses the discontinued MatheusGViana OptiScaler build. Reinstall to switch it to the selected official OptiScaler version with AMD-NR-bridge.")
                    : GetResourceString("TxtSetupNrBridgeInfo", "Uses GoldenNights' AMD-NR-bridge (third-party) on top of the selected official OptiScaler version.");
            // Linux with a mod version picked: the "mod + OptiScaler" note takes the swap hint's place.
            bool linuxNrInfoShown = UpdateLinuxNrInfo();
            if (swapOnlyHintPanel != null) swapOnlyHintPanel.IsVisible = !danielOnlyActive && !bridgeModeActive && !isNone && !linuxNrInfoShown;
            if (moddedWarningPanel != null) moddedWarningPanel.IsVisible = bridgeModeActive;
            SetDanielOnlyDx12InfoVisible(danielOnlyActive);

            if (disableFakenvapi)
            {
                if (cmbFakenvapi != null)
                {
                    cmbFakenvapi.IsEnabled = false;
                    cmbFakenvapi.SelectedIndex = 0; // Reset to "None"
                    ToolTip.SetTip(cmbFakenvapi, includedInPackage ? "Included in OptiScaler 0.9+" : null);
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
                    ToolTip.SetTip(cmbNukemFG, "Included in OptiScaler 0.9+");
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
        /// doesn't touch any of these).
        /// </summary>
        private bool IsHelixSRSelected()
        {
            var tag = (this.FindControl<ComboBox>("CmbHelixSRVersion")?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            return !string.IsNullOrEmpty(tag) && !tag.Equals("none", StringComparison.OrdinalIgnoreCase);
        }

        private void UpdateLockedOptionsForNoneSelection(bool isNone)
        {
            var cmbInjection = this.FindControl<ComboBox>("CmbInjectionMethod");
            var cmbOptiPatcher = this.FindControl<ComboBox>("CmbOptiPatcherVersion");
            var cmbProfile = this.FindControl<ComboBox>("CmbProfile");
            var btnFrameGeneration = this.FindControl<Button>("BtnFrameGeneration");
            var cmbUpscalingQuality = this.FindControl<ComboBox>("CmbUpscalingQuality");
            var cmbOutputUpscaler = this.FindControl<ComboBox>("CmbOutputUpscaler");

            bool enabled = !isNone;
            // HelixSR installs its own OptiScaler build under the chosen proxy name (README: use
            // winmm.dll/version.dll when the game already ships dxgi.dll), so it needs this selector.
            if (cmbInjection != null) cmbInjection.IsEnabled = enabled || IsHelixSRSelected();
            if (cmbOptiPatcher != null) cmbOptiPatcher.IsEnabled = enabled;
            if (cmbProfile != null) cmbProfile.IsEnabled = enabled;
            if (btnFrameGeneration != null) btnFrameGeneration.IsEnabled = enabled;
            if (cmbUpscalingQuality != null) cmbUpscalingQuality.IsEnabled = enabled;
            if (cmbOutputUpscaler != null) cmbOutputUpscaler.IsEnabled = enabled;
        }

        internal static bool IsVersionGreaterOrEqual(string? ver, int targetMajor, int targetMinor)
        {
            if (string.IsNullOrEmpty(ver)) return false;

            // Strip channel prefixes such as "helixsr:" so fork tags compare like plain versions
            if (ver.StartsWith("helixsr:", StringComparison.OrdinalIgnoreCase))
                ver = ver.Substring("helixsr:".Length);

            // Extract numeric prefix (e.g. "0.9.1" from "v0.9.1-beta" or "0.9.1-beta")
            var m = Regex.Match(ver, "^v?(\\d+(?:\\.\\d+)*)");
            if (!m.Success) return false;

            if (!Version.TryParse(m.Groups[1].Value, out var parsed)) return false;

            if (parsed.Major > targetMajor) return true;
            if (parsed.Major < targetMajor) return false;
            // Majors equal
            var minor = parsed.Minor;
            return minor >= targetMinor;
        }
    }
}
