// Phase 3 split: quick-install add-on helpers.
using Avalonia.Media;
using Avalonia.Threading;
using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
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
    public partial class MainWindow
    {
        private async Task InstallQuickExtrasAsync(Game selectedGame, QuickInstallResult result)
        {
            // ── FSR 4 Swap DLL injection (respect configured default extras)
            var configuredExtras = _componentService.Config.DefaultExtrasVersion;
            if (configuredExtras == ComponentManagementService.LatestAvailableTag)
                configuredExtras = await _componentService.ResolveLatestExtrasVersionAsync(
                    _componentService.Config.DefaultExtrasVariant ?? Fsr4DllVariant.Int8, result.PreferredGpu);
            if (!string.IsNullOrEmpty(configuredExtras) && !configuredExtras.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                var configuredExtrasNeedsInt8Fallback = _componentService.UsesLegacyFsr4Int8Fallback(configuredExtras);
                try
                {
                    ShowToast(string.Format(GetResourceString("TxtDownloadingExtrasFormat", "Downloading FSR 4 Swap v{0}... {1}%"), configuredExtras, 0), showProgress: true, progressPercent: 0);
                    string extrasDllPath;
                    var extrasProgress = new Progress<double>(p => UpdateToastProgress(string.Format(GetResourceString("TxtDownloadingExtrasFormat", "Downloading FSR 4 Swap v{0}... {1}%"), configuredExtras, (int)p), p));
                    extrasDllPath = await _componentService.DownloadExtrasDllAsync(configuredExtras, extrasProgress);

                    // Copy into game directory
                    var installSvc = AppServices.Installations;
                    var gameDir = result.GameDir ?? installSvc.DetermineInstallDirectory(selectedGame) ?? selectedGame.InstallPath;
                    var destPath = System.IO.Path.Combine(gameDir, System.IO.Path.GetFileName(extrasDllPath));
                    if (!File.Exists(extrasDllPath))
                        throw new Exception("FSR 4 Swap package is corrupt or incomplete.");
                    File.Copy(extrasDllPath, destPath, overwrite: true);
                    if (configuredExtrasNeedsInt8Fallback)
                    {
                        var customAmdxc64Path = _componentService.GetCachedCustomAmdxc64Path(configuredExtras);
                        if (customAmdxc64Path != null)
                            installSvc.InstallCustomAmdxc64(gameDir, customAmdxc64Path);
                        // The fallback configuration only applies to INT8 packages.
                        installSvc.ConfigureFsr4IntFallback(gameDir, result.IsRdna4, result.IsRdna2);
                    }
                    selectedGame.Fsr4ExtraVersion = configuredExtras;
                    ShowToast($"FSR 4 Swap v{configuredExtras} injected", showProgress: false, progressPercent: null);
                    Dispatcher.UIThread.Post(() =>
                    {
                        var icon = this.FindControl<TextBlock>("TxtToastIcon");
                        if (icon != null) icon.Text = string.Empty;
                    });
                }
                catch (Exception ex)
                {
                    HideToast();
                    await new ConfirmDialog(
                        this,
                        GetResourceString("TxtWarning", "Warning"),
                        UserErrorFormatter.Format(GetResourceString("TxtQuickFsr4SwapErrorFormat",
                            "FSR 4 Swap download/inject failed (OptiScaler was still installed):\n{0}"), ex),
                        isAlert: true
                    ).ShowDialog<bool>(this);
                }
            }
        }

        private async Task<string?> InstallQuickOptiPatcherAsync(Game selectedGame, string? resolvedGameDir)
        {
            // ── OptiPatcher install (auto-select the latest version when the wiki's
            // Compatibility List flags this game as needing it; otherwise respect
            // the user's configured default)
            var configuredPatcher = _componentService.Config.DefaultOptiPatcherVersion;
            var patcherIsAuto = string.IsNullOrEmpty(configuredPatcher) ||
                                configuredPatcher.Equals("auto", StringComparison.OrdinalIgnoreCase);
            try
            {
                if (patcherIsAuto &&
                    _viewServices.CompatibilityList.TryGetForGame(selectedGame.Name, out var compatEntryForPatcher) &&
                    compatEntryForPatcher != null && compatEntryForPatcher.OptiPatcherSupported)
                {
                    configuredPatcher = await _componentService.ResolveLatestOptiPatcherVersionAsync()
                                        ?? configuredPatcher;
                }
            }
            catch (Exception ex) { DebugWindow.Log($"[QuickInstall] Compatibility List lookup failed: {ex.Message}"); }

            // "auto" is a sentinel meaning "only install if the Compatibility List flags
            // this game as needing it" — if that lookup above didn't resolve a real version,
            // configuredPatcher is still literally the string "auto", which is not a real
            // OptiPatcher release and must not be downloaded as one (that's the "Cannot
            // install OptiScaler vauto: No OptiPatcher.asi asset found" error). Skip instead.
            if (patcherIsAuto && configuredPatcher != null && configuredPatcher.Equals("auto", StringComparison.OrdinalIgnoreCase))
                configuredPatcher = null;

            if (!string.IsNullOrEmpty(configuredPatcher) && !configuredPatcher.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    ShowToast($"Downloading OptiPatcher v{configuredPatcher}...", showProgress: true, progressPercent: 0);
                    var patcherProgress = new Progress<double>(p =>
                        UpdateToastProgress($"Downloading OptiPatcher v{configuredPatcher}... {(int)p}%", p));

                    var optiPatcherAsiPath = await _componentService.DownloadOptiPatcherAsync(configuredPatcher, patcherProgress);

                    ShowToast("Installing OptiPatcher...", showProgress: true, progressPercent: null);

                    await Task.Run(() =>
                    {
                        var installSvc = AppServices.Installations;
                        var gameDir = resolvedGameDir ?? installSvc.DetermineInstallDirectory(selectedGame) ?? selectedGame.InstallPath;

                        installSvc.InstallAsiPlugin(gameDir, optiPatcherAsiPath);

                        // Re-run the spoofing override now that OptiPatcher.asi actually
                        // exists on disk — InstallOptiScaler's own ApplySpoofingSettings
                        // call ran before this block copied the .asi, so its "Nukem needs
                        // Dxgi=true on OptiPatcher games" check always saw no OptiPatcher
                        // installed yet and left Dxgi=auto untouched.
                        installSvc.ApplySpoofingSettings(selectedGame, _componentService.Config.DefaultDxgiSpoofing ?? "auto", gameDir);
                    });
                }
                catch (Exception ex)
                {
                    HideToast();
                    await new ConfirmDialog(
                        this,
                        GetResourceString("TxtWarning", "Warning"),
                        UserErrorFormatter.Format(GetResourceString("TxtQuickOptiPatcherErrorFormat",
                            "OptiPatcher download/inject failed (OptiScaler was still installed):\n{0}"), ex),
                        isAlert: true
                    ).ShowDialog<bool>(this);
                }
            }

            return configuredPatcher;
        }

        private async Task InstallQuickXeFGUnlockAsync(Game selectedGame, string? resolvedGameDir)
        {
            // ── XeFGUnlock install (whenever XeFg output is selected) ───────────
            var installXeFGUnlock = selectedGame.FrameGenerationSettings?.Output == FrameGenerationOutput.XeFg;
            if (installXeFGUnlock)
            {
                try
                {
                    // Empty resolves to latest inside DownloadXeFGUnlockAsync.
                    var xeFGUnlockVersion = _componentService.LatestXeFGUnlockVersion ?? "";

                    ShowToast("Downloading XeSS MFG unlock plugin...", showProgress: true, progressPercent: 0);
                    var xeFGUnlockProgress = new Progress<double>(p =>
                        UpdateToastProgress($"Downloading XeSS MFG unlock plugin... {(int)p}%", p));

                    var xeFGUnlockAsiPath = await _componentService.DownloadXeFGUnlockAsync(xeFGUnlockVersion, xeFGUnlockProgress);

                    ShowToast("Installing XeSS MFG unlock plugin...", showProgress: true, progressPercent: null);

                    await Task.Run(() =>
                    {
                        var installSvc = AppServices.Installations;
                        var gameDir = resolvedGameDir ?? installSvc.DetermineInstallDirectory(selectedGame) ?? selectedGame.InstallPath;
                        installSvc.InstallAsiPlugin(gameDir, xeFGUnlockAsiPath);
                    });
                }
                catch (Exception ex)
                {
                    HideToast();
                    await new ConfirmDialog(
                        this,
                        GetResourceString("TxtWarning", "Warning"),
                        UserErrorFormatter.Format(GetResourceString("TxtQuickXeFgUnlockErrorFormat",
                            "XeSS MFG unlock plugin download/inject failed (OptiScaler was still installed):\n{0}"), ex),
                        isAlert: true
                    ).ShowDialog<bool>(this);
                }
            }
        }

        private async Task ApplyQuickPostInstallSettingsAsync(Game selectedGame, string versionToInstall, QuickInstallResult result)
        {
            // ── Frame Generation / Upscaling Quality / Output Upscaler (respect configured defaults)
            try
            {
                var postInstallSvc = AppServices.Installations;
                var postInstallGameDir = result.GameDir ?? postInstallSvc.DetermineInstallDirectory(selectedGame) ?? selectedGame.InstallPath;

                if (selectedGame.FrameGenerationSettings != null && selectedGame.FrameGenerationSettings.Route != FrameGenerationRoute.Disabled)
                {
                    postInstallSvc.ApplyFrameGenerationSettings(selectedGame, postInstallGameDir, result.PreferredGpu, versionToInstall);
                }

                var defaultQuality = _componentService.Config.DefaultUpscalingQualityPreset;
                if (defaultQuality.HasValue && defaultQuality.Value != UpscalingQualityPreset.GameControlled)
                {
                    selectedGame.UpscalingQualitySettings = new GameUpscalingQualitySettings
                    {
                        Preset = defaultQuality.Value,
                        CustomRatio = _componentService.Config.DefaultUpscalingCustomRatio ?? 1.5
                    };
                    postInstallSvc.ApplyUpscalingQualitySettings(selectedGame, postInstallGameDir);
                }

                var defaultOutputUpscaler = _componentService.Config.DefaultOutputUpscalerBackend;
                if (defaultOutputUpscaler.HasValue && defaultOutputUpscaler.Value != OutputUpscalerBackend.Default)
                {
                    selectedGame.OutputUpscalerSettings = new GameOutputUpscalerSettings { Backend = defaultOutputUpscaler.Value };
                    postInstallSvc.ApplyOutputUpscalerSettings(selectedGame, postInstallGameDir);
                }
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[QuickInstall] Failed to apply default Frame Generation/Quality/Output Upscaler settings: {ex.Message}");
            }
        }

        private async Task ApplyQuickBridgeAsync(Game selectedGame, QuickInstallResult result, bool modeBBridge)
        {
            // "Mod + OptiScaler": AMD-NR-bridge goes last, over every OptiScaler.ini layer above.
            if (modeBBridge)
            {
                try
                {
                    var bridgeGameDir = result.GameDir ?? AppServices.Installations.DetermineInstallDirectory(selectedGame) ?? selectedGame.InstallPath;
                    if (_platform.IsWindows())
                        await _viewServices.AmdNrBridge.EnsureAppliedAsync(selectedGame, bridgeGameDir);
                    else
                        // Linux: no bridge — OptiScaler's ini values + Steam launch options.
                        await LinuxNrInstallHelper.FinishWithOptiScalerAsync(this, selectedGame, bridgeGameDir, result.InjectionMethod);
                }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[QuickInstall] AMD-NR-bridge could not be applied: {ex.Message}");
                    await new ConfirmDialog(this, GetResourceString("TxtWarning", "Warning"),
                        string.Format(GetResourceString("TxtSetupNrBridgeApplyFailedFormat",
                            "AMD-NR-bridge could not be applied: {0}\n\nOptiScaler itself was installed. Reinstall from Manage to try again."), UserErrorFormatter.Describe(ex)),
                        isAlert: true).ShowDialog<bool>(this);
                }
            }
        }

        private async Task FinishQuickInstallAsync(Game selectedGame, string versionToInstall, QuickInstallResult result, string? patcherVersion)
        {
            // Update game status
            selectedGame.IsOptiscalerInstalled = true;
            selectedGame.OptiscalerVersion = versionToInstall;

            // Refresh UI
            RefreshGameLists();

            _persistenceService.SaveGames(_allGames);

            // Final toast: report what was installed
            var parts = new System.Collections.Generic.List<string> { $"OptiScaler {versionToInstall}" };
            if (result.FakenvapiVersion != null)
                parts.Add($"Fakenvapi {result.FakenvapiVersion}");
            if (result.NukemFGVersion != null)
                parts.Add($"NukemFG {result.NukemFGVersion}");
            var configuredExtrasFinal = _componentService.Config.DefaultExtrasVersion;
            if (!string.IsNullOrEmpty(configuredExtrasFinal) && !configuredExtrasFinal.Equals("none", StringComparison.OrdinalIgnoreCase))
                parts.Add($"FSR 4 Swap {configuredExtrasFinal}");
            if (!string.IsNullOrEmpty(patcherVersion) && !patcherVersion.Equals("none", StringComparison.OrdinalIgnoreCase))
                parts.Add($"OptiPatcher {patcherVersion}");

            ShowToast($"Installed {string.Join(" + ", parts)}", showProgress: false, progressPercent: null);
            Dispatcher.UIThread.Post(() =>
            {
                var icon = this.FindControl<TextBlock>("TxtToastIcon");
                if (icon != null) icon.Text = string.Empty;
            });

            await HideToastAfterAsync(1500);

            await ConfirmDialog.VerifyIniAfterInstallAsync(this,
                result.GameDir ?? AppServices.Installations.DetermineInstallDirectory(selectedGame) ?? selectedGame.InstallPath);
        }

        internal async void BtnRemoveGame_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    if (sender is Button button && button.DataContext is Game game)
                    {
                        var title = GetResourceString("TxtRemoveGameTitle", "Remove Game");
                        var confirmFormat = GetResourceString("TxtRemoveGameConfirm", "Are you sure you want to remove '{0}' from the list?");
                        var message = string.Format(confirmFormat, game.Name);

                        var dialog = new ConfirmDialog(this, title, message, false);
                        var result = await dialog.ShowDialog<bool>(this); // true if confirmed

                        if (result)
                        {
                            _allGames.Remove(game);
                            ApplyFilter(_txtSearch?.Text);
                            _persistenceService.SaveGames(_allGames);
                            RefreshGameLists();
                            UpdateEmptyLibraryState();
                        }
                    }
                }
                catch (Exception ex) { DebugWindow.Log($"[MainWindow] Remove game failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnRemoveGame_Click));
            }
        }

        private async Task LoadGpuInfoAsync()
        {
            try
            {
                if (_txtGpuInfo == null) return;

                GpuInfo? gpu;
                if (_lastDetectedGpu != null)
                {
                    gpu = _lastDetectedGpu;
                }
                else
                {
                    _txtGpuInfo!.Text = GetResourceString("TxtDefaultGpu", "Detecting GPU...");
                    gpu = await Task.Run(() =>
                    {
                        if (_gpuService != null)
                        {
                            try
                            {
                                return GpuSelectionHelper.GetPreferredGpu(_gpuService, _componentService.Config.DefaultGpuId);
                            }
                            catch { return null; }
                        }
                        return null;
                    });
                    _lastDetectedGpu = gpu;
                }

                void UpdateBadge()
                {
                    if (gpu != null)
                    {
                        string icon = "⚪";
                        IBrush color = Brushes.Gray;

                        switch (gpu.Vendor)
                        {
                            case GpuVendor.NVIDIA:
                                icon = "🟢"; color = new SolidColorBrush(Color.FromRgb(118, 185, 0)); break;
                            case GpuVendor.AMD:
                                icon = "🔴"; color = new SolidColorBrush(Color.FromRgb(237, 28, 36)); break;
                            case GpuVendor.Intel:
                                icon = "🔵"; color = new SolidColorBrush(Color.FromRgb(0, 113, 197)); break;
                        }

                        const int maxGpuNameLength = 40;
                        var displayName = gpu.Name.Length > maxGpuNameLength
                            ? gpu.Name.Substring(0, maxGpuNameLength).TrimEnd() + "…"
                            : gpu.Name;

                        _txtGpuInfo!.Text = $"{icon} {displayName}";
                        _txtGpuInfo.Foreground = color;
                        ToolTip.SetTip(_txtGpuInfo, $"{gpu.Name}\nVendor: {gpu.Vendor}\nVRAM: {gpu.VideoMemoryGB}\nDriver: {gpu.DriverVersion}");
                    }
                    else
                    {
                        _txtGpuInfo!.Text = GetResourceString("TxtNoGpu", "⚠️ No GPU detected");
                        _txtGpuInfo.Foreground = Brushes.Orange;
                        ToolTip.SetTip(_txtGpuInfo, GetResourceString("TxtNoGpuTip", "No GPU was detected on this system"));
                    }
                }

                if (Dispatcher.UIThread.CheckAccess())
                    UpdateBadge();
                else
                    Dispatcher.UIThread.Post(UpdateBadge);
            }
            catch (Exception ex)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (_txtGpuInfo != null)
                    {
                        _txtGpuInfo.Text = GetResourceString("TxtGpuFail", "⚠️ GPU detection failed");
                        _txtGpuInfo.Foreground = Brushes.Gray;
                        var format = GetResourceString("TxtGpuFailTipFormat", "Error detecting GPU: {0}");
                        ToolTip.SetTip(_txtGpuInfo, string.Format(format, UserErrorFormatter.Describe(ex)));
                    }
                });
            }
        }

        private void ReseedQuickInstallFrameGeneration(Game selectedGame)
        {
            // Re-seed from the configured default (cloned, so ApplyFrameGenerationSettings
            // below stamping AppliedAtUtc on it doesn't mutate the shared default object)
            // whenever this game's FG hasn't actually been applied yet — same AppliedAtUtc
            // check as ManageGameWindow.SetupFrameGenerationButton (IsOptiscalerInstalled is
            // always false here, we're in the install branch, so that half of that check is
            // implied). Without this, a game whose FrameGenerationSettings was ever touched
            // (e.g. just by opening Manage once) stayed frozen on that stale snapshot forever
            // and silently ignored any default configured afterward — Quick Install only
            // picked up a new default after Manage happened to be reopened for that game.
            var defaultFgSettings = _componentService.Config.DefaultFrameGenerationSettings;
            if ((selectedGame.FrameGenerationSettings == null || selectedGame.FrameGenerationSettings.AppliedAtUtc == null) && defaultFgSettings != null)
            {
                selectedGame.FrameGenerationSettings = new GameFrameGenerationSettings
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
        }

        private async Task<string?> ResolveDlssEnablerCacheForQuickInstallAsync(Game selectedGame, bool mfgWithEnabler)
        {
            var quickInstallDlssEnablerCacheDir = string.Empty;
            if (mfgWithEnabler)
            {
                var enablerVersion = selectedGame.FrameGenerationSettings!.DlssEnablerVersion;
                if (string.IsNullOrEmpty(enablerVersion))
                {
                    HideToast();
                    await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                        GetResourceString("TxtNoDlssEnablerVersionSelected", "No DLSS Enabler version selected. Configure Frame Generation for this game first."),
                        isAlert: true).ShowDialog<bool>(this);
                    return null;
                }

                if (ComponentManagementService.IsDlssEnablerMirrorTag(enablerVersion))
                {
                    var mirrorVersion = ComponentManagementService.StripDlssEnablerMirrorTag(enablerVersion);
                    quickInstallDlssEnablerCacheDir = _componentService.GetDlssEnablerMirrorCachePath(mirrorVersion);
                    if (!_componentService.IsDlssEnablerMirrorCached(mirrorVersion))
                    {
                        try
                        {
                            ShowToast($"Downloading DLSS Enabler v{mirrorVersion}...", showProgress: true, progressPercent: 0);
                            var dlssEnablerProgress = new Progress<double>(p =>
                                UpdateToastProgress($"Downloading DLSS Enabler v{mirrorVersion}... {(int)p}%", p));
                            quickInstallDlssEnablerCacheDir = await _componentService.DownloadDlssEnablerMirrorAsync(mirrorVersion, dlssEnablerProgress);
                        }
                        catch (Exception downloadEx)
                        {
                            HideToast();
                            await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                                UserErrorFormatter.Describe(downloadEx), isAlert: true)
                                .ShowDialog<bool>(this);
                            return null;
                        }
                    }
                }
                else
                {
                    quickInstallDlssEnablerCacheDir = _componentService.GetDlssEnablerCachePath(enablerVersion);
                }
            }

            return quickInstallDlssEnablerCacheDir;
        }
    }
}
