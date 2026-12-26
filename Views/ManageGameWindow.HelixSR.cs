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
        private string GetResourceString(string key, string fallback)
        {
            return Application.Current?.TryFindResource(key, out var res) == true && res is string str ? str : fallback;
        }

        private void PopulateHelixSRComboBox(ComponentManagementService componentService)
        {
            var cmb = this.FindControl<ComboBox>("CmbHelixSRVersion");
            var panel = this.FindControl<StackPanel>("PanelHelixSRVersion");
            if (cmb == null) return;
            cmb.SelectionChanged -= CmbHelixSRVersion_SelectionChanged;
            cmb.Items.Clear();
            cmb.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtOptiVersionNone", "None"), Tag = "none" });
            try
            {
                // Third-party OptiScaler fork: opt-in behind Experimental Features, like the other
                // community mods (DLSS-NR-on-AMD, RenoDX).
                var versions = componentService.HelixSRAvailableVersions;
                if (componentService.Config.ShowExperimentalFeatures && versions != null && versions.Count > 0)
                {
                    foreach (var v in versions)
                    {
                        bool isLatest = string.Equals(v, componentService.LatestHelixSRVersion, StringComparison.OrdinalIgnoreCase);
                        if (isLatest)
                        {
                            var stack = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
                            stack.Children.Add(new TextBlock { Text = v, VerticalAlignment = VerticalAlignment.Center });
                            stack.Children.Add(new Border
                            {
                                CornerRadius = new CornerRadius(4),
                                Background = new SolidColorBrush(Color.Parse("#22D3EE")),
                                Padding = new Thickness(5, 1),
                                Child = new TextBlock { Text = "LATEST", FontSize = 10, Foreground = Brushes.White, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center }
                            });
                            cmb.Items.Add(new ComboBoxItem { Content = stack, Tag = v });
                        }
                        else
                        {
                            cmb.Items.Add(new ComboBoxItem { Content = v, Tag = v });
                        }
                    }
                    if (panel != null) panel.IsVisible = true;
                }
                else
                {
                    if (panel != null) panel.IsVisible = false;
                }
            }
            catch { if (panel != null) panel.IsVisible = false; }
            // HelixSR defaults to "None": it is an alternative to OptiScaler, and the OptiScaler
            // combo defaults to a real version, so pre-selecting HelixSR would conflict.
            // The last user selection is still saved to config (see CmbHelixSRVersion_SelectionChanged).
            cmb.SelectedIndex = 0;
            cmb.SelectionChanged += CmbHelixSRVersion_SelectionChanged;
        }

        private void CmbHelixSRVersion_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            try
            {
                var cmb = sender as ComboBox;
                var tag = (cmb?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                if (!string.IsNullOrEmpty(tag) && !tag.Equals("none", StringComparison.OrdinalIgnoreCase))
                {
                    // Mutual exclusivity: selecting HelixSR clears any real OptiScaler selection
                    // (switches OptiScaler to "None", enabling DLL-swap-style HelixSR-only install).
                    var optiCmb = this.FindControl<ComboBox>("CmbOptiVersion");
                    if (optiCmb != null)
                    {
                        var optiTag = (optiCmb.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                        if (!string.IsNullOrEmpty(optiTag) && !optiTag.Equals("none", StringComparison.OrdinalIgnoreCase))
                        {
                            optiCmb.SelectionChanged -= CmbOptiVersion_SelectionChanged;
                            optiCmb.SelectedIndex = 0;
                            optiCmb.SelectionChanged += CmbOptiVersion_SelectionChanged;
                            UpdateCheckboxStatesForVersion(optiCmb);
                            UpdateInstallButtonsForSwapState();
                        }
                    }

                    // Mutual exclusivity: selecting HelixSR clears any real Extras (FSR4 swap) selection.
                    var extrasCmb = this.FindControl<ComboBox>("CmbExtrasVersion");
                    if (extrasCmb != null)
                    {
                        var extrasTag = (extrasCmb.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                        if (!string.IsNullOrEmpty(extrasTag) && !extrasTag.Equals("none", StringComparison.OrdinalIgnoreCase))
                        {
                            extrasCmb.SelectionChanged -= CmbExtrasVersion_SelectionChanged;
                            extrasCmb.SelectedIndex = 0;
                            extrasCmb.SelectionChanged += CmbExtrasVersion_SelectionChanged;
                            UpdateInstallButtonsForSwapState();
                            RefreshInstallActionAvailability();
                        }
                    }

                    var cs = AppServices.Components;
                    cs.Config.DefaultHelixSRVersion = tag;
                    cs.SaveConfiguration();
                }
            }
            catch { }
            var optiTagNow = (this.FindControl<ComboBox>("CmbOptiVersion")?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            UpdateLockedOptionsForNoneSelection(string.Equals(optiTagNow, "none", StringComparison.OrdinalIgnoreCase));
            ApplyHelixSRLocks();
            UpdateInstallButtonsForSwapState();
            RefreshInstallActionAvailability();
        }

        /// <summary>Sets the HelixSR selector back to "None" without firing its handler.</summary>
        private void ResetHelixSRSelection()
        {
            var cmb = this.FindControl<ComboBox>("CmbHelixSRVersion");
            if (cmb == null || cmb.SelectedIndex <= 0) return;
            cmb.SelectionChanged -= CmbHelixSRVersion_SelectionChanged;
            cmb.SelectedIndex = 0;
            cmb.SelectionChanged += CmbHelixSRVersion_SelectionChanged;
            ApplyHelixSRLocks();
        }

        /// <summary>The HelixSR install path only copies HelixSR's own files: RenoDX and DXGI
        /// spoofing would be silently skipped, so lock them (and clear RenoDX) while it is selected.</summary>
        private void ApplyHelixSRLocks()
        {
            bool helixOn = IsHelixSRSelected();
            var renodx = this.FindControl<ComboBox>("CmbRenodxVersion");
            if (renodx != null)
            {
                if (helixOn && renodx.SelectedIndex > 0) renodx.SelectedIndex = 0;
                renodx.IsEnabled = !helixOn;
            }
            var spoofing = this.FindControl<ComboBox>("CmbSpoofing");
            if (spoofing != null) spoofing.IsEnabled = !helixOn;
        }

        private async Task ExecuteHelixSRInstallAsync(bool isManualMode)
        {
            var cmbHelix = this.FindControl<ComboBox>("CmbHelixSRVersion");
            var helixItem = cmbHelix?.SelectedItem as ComboBoxItem;
            var helixTag = helixItem?.Tag?.ToString();
            if (string.IsNullOrEmpty(helixTag) || helixTag.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                await new ConfirmDialog(this, GetResourceString("TxtError", "Error"), GetResourceString("TxtSelectHelixSRVersion", "Select a HelixSR version.")).ShowDialog<object>(this);
                return;
            }

            var selectedItem = this.FindControl<ComboBox>("CmbInjectionMethod")?.SelectedItem as ComboBoxItem;
            var injectionMethod = selectedItem?.Tag?.ToString();
            if (string.IsNullOrEmpty(injectionMethod)) injectionMethod = "dxgi.dll";
            if (injectionMethod.Equals("auto", StringComparison.OrdinalIgnoreCase)) injectionMethod = "dxgi.dll";

            // "Mod + OptiScaler": danielblnc's mod is always installed as dbghelp.dll
            if (_game.InstalledDlssNrOnAmdMode == AmdNrBridgeService.BridgeMode &&
                injectionMethod.Equals("dbghelp.dll", StringComparison.OrdinalIgnoreCase))
            {
                injectionMethod = "dxgi.dll";
            }
            if (!_platform.IsWindows() && _game.IsDlssNrOnAmdInstalled &&
                new[] { "version.dll", "d3d12.dll", "d3d12core.dll", "amdhip64_7.dll" }.Contains(injectionMethod, StringComparer.OrdinalIgnoreCase))
            {
                injectionMethod = "dxgi.dll";
            }

            string? overrideGameDir = null;
            if (isManualMode)
            {
                var files = await this.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions()
                {
                    Title = "Select Game Executable (Main .exe)",
                    AllowMultiple = false,
                    FileTypeFilter = new[]
                    {
                        new FilePickerFileType("Executable Files (*.exe)")
                        {
                            Patterns = new[] { "*.exe" }
                        },
                        new FilePickerFileType("All files")
                        {
                            Patterns = new[] { "*.*" }
                        }
                    }
                });

                if (files == null || !files.Any()) return;
                overrideGameDir = System.IO.Path.GetDirectoryName(files[0].Path.LocalPath);
            }

            try
            {
                Dispatcher.UIThread.Post(() =>
                {
                    var bdProgress = this.FindControl<Border>("BdProgress");
                    var prgDownload = this.FindControl<ProgressBar>("PrgDownload");
                    var txtProgressState = this.FindControl<TextBlock>("TxtProgressState");
                    if (bdProgress != null) bdProgress.IsVisible = true;
                    if (prgDownload != null) { prgDownload.IsIndeterminate = true; }
                    if (txtProgressState != null) txtProgressState.Text = string.Format(GetResourceString("TxtDownloadingHelixSRFormat", "Downloading HelixSR {0}..."), helixTag);
                });
                var compSvc2 = AppServices.Components;
                var helixCache = await compSvc2.DownloadHelixSRAsync(helixTag);

                // HelixSR's ZIP has no DLSS network (its own setup builds it from NVIDIA's DLL), so
                // HLX DLSS would not run from this install: say so and let the user decide.
                if (!ComponentManagementService.IsHelixSRNetworkBuilt(helixCache))
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        var bdProgress = this.FindControl<Border>("BdProgress");
                        if (bdProgress != null) bdProgress.IsVisible = false;
                    });
                    var proceed = await new ConfirmDialog(this,
                        GetResourceString("TxtHelixSRNoNetworkTitle", "HLX DLSS is not built"),
                        GetResourceString("TxtHelixSRNoNetworkMsg", "This HelixSR package does not include HLX DLSS: HelixSR builds it on your PC from NVIDIA's DLSS file, and this app can't do that step.\n\nIf you install now, HelixSR Scaler and HLX FSR 4 will work, but the game's DLSS option will not use HLX DLSS. To use HLX DLSS, install HelixSR in this game with HelixSR Desktop instead.\n\nInstall anyway?"),
                        confirmText: GetResourceString("TxtAntiCheatInstallAnyway", "Install anyway")).ShowDialog<bool>(this);
                    if (!proceed) return;
                    Dispatcher.UIThread.Post(() =>
                    {
                        var bdProgress = this.FindControl<Border>("BdProgress");
                        if (bdProgress != null) bdProgress.IsVisible = true;
                    });
                }
                Dispatcher.UIThread.Post(() =>
                {
                    var txtProgressState = this.FindControl<TextBlock>("TxtProgressState");
                    if (txtProgressState != null) txtProgressState.Text = string.Format(GetResourceString("TxtInstallingHelixSRFormat", "Installing HelixSR {0}..."), helixTag);
                });
                await Task.Run(() =>
                {
                    var inst = AppServices.Installations;
                    inst.InstallHelixSR(_game, helixCache, injectionMethod, helixTag, overrideGameDir);
                });
                Dispatcher.UIThread.Post(() =>
                {
                    var bdProgress = this.FindControl<Border>("BdProgress");
                    if (bdProgress != null) bdProgress.IsVisible = false;
                });
                _game.IsOptiscalerInstalled = true;
                _game.OptiscalerVersion = helixTag;
                _game.IsHelixSRInstalled = true;
                _game.HelixSRVersion = helixTag;
                UpdateStatus();
                RefreshInstallActionAvailability();
                NeedsScan = true;
                LoadComponents();
                SafeFireAndForget.Run(() => ShowToastAsync(string.Format(GetResourceString("TxtInstallSuccessFormat", "{0} installed successfully!"), "HelixSR " + helixTag)), context: nameof(ExecuteHelixSRInstallAsync));
                await ConfirmDialog.VerifyIniAfterInstallAsync(this,
                    AppServices.Installations.DetermineInstallDirectory(_game) ?? _game.InstallPath);
                await new ConfirmDialog(this, GetResourceString("TxtHelixSRTitle", "HelixSR"),
                    string.Format(GetResourceString("TxtInstallSuccessFormat", "{0} installed successfully!"), "HelixSR " + helixTag)).ShowDialog<object>(this);
            }
            catch (Exception hexEx)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    var bdProgress = this.FindControl<Border>("BdProgress");
                    if (bdProgress != null) bdProgress.IsVisible = false;
                });
                await new ConfirmDialog(this, GetResourceString("TxtError", "Error"), UserErrorFormatter.Describe(hexEx)).ShowDialog<object>(this);
            }
        }
    }
}
