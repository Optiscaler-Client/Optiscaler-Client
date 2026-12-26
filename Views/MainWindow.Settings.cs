// Phase 3 presentation split: MainWindow shell member group.
using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using System.Collections.ObjectModel;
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
        internal void CmbLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializingLanguage) return;
            var cmbLanguage = sender as ComboBox;
            if (cmbLanguage?.SelectedItem is ComboBoxItem selectedItem)
            {
                string? langCode = selectedItem.Tag?.ToString();
                if (!string.IsNullOrEmpty(langCode) && App.ChangeLanguage(langCode))
                {
                    _componentService.Config.Language = langCode;
                    _componentService.SaveConfiguration();
                }
            }
        }

        internal async void BtnManageCache_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var cacheWindow = new CacheManagementWindow(this);
                    await cacheWindow.ShowDialog<object>(this);
                }
                catch (Exception ex) { DebugWindow.Log($"[MainWindow] Cache management dialog failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnManageCache_Click));
            }
        }

        internal void BtnOpenAppCacheFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var baseDir = AppPaths.GetAppDataRoot();
                PlatformServiceFactory.CreateShellService().OpenFolder(baseDir);
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[MainWindow] Failed to open app data folder: {ex.Message}");
            }
        }

        internal async void BtnClearAppCache_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var baseDir = AppPaths.GetAppDataRoot();
                string Root(string name) => System.IO.Path.Combine(baseDir, name);

                var gameFiles = new[] { Root("games.json"), Root(GameAnalyzerService.AnalysisCacheFileName) };
                var settingsFile = Root("config.json");
                var uiStateFile = Root("ui-state.json");

                // Every component's version/release cache lives as its own top-level *.json file here
                // (releases_cache.json, fakenvapi_cache.json, streamline_releases_cache.json, ...).
                // Enumerating instead of a hardcoded list keeps this category complete as caches are
                // added; the game library and settings files are their own categories.
                var dataCacheFiles = System.IO.Directory.GetFiles(baseDir, "*.json")
                    .Where(f => f != settingsFile && f != uiStateFile && !gameFiles.Contains(f))
                    .ToArray();

                // Each category: label, files, folders, checked by default, and whether the app must close
                // afterwards (data held in memory would otherwise be stale or written back). Settings are
                // opt-in so a cleanup doesn't silently reset the user's configuration. Covers and icons
                // only need the in-memory paths cleared.
                var categories = new (string Label, string[] Files, string[] Dirs, bool Default, bool NeedsRestart)[]
                {
                    (GetResourceString("TxtClearCacheOptGames", "Scanned games"), gameFiles, [], true, true),
                    (GetResourceString("TxtClearCacheOptCovers", "Cover art and icons"), [], [Root("Covers"), Root("Icons")], true, false),
                    (GetResourceString("TxtClearCacheOptVersionData", "Cached version and online data"), dataCacheFiles, [], true, true),
                    (GetResourceString("TxtClearCacheOptDownloads", "Downloaded OptiScaler and extras files"), [], [Root("Cache")], true, true),
                    (GetResourceString("TxtClearCacheOptSettings", "App settings"), [settingsFile, uiStateFile], [Root("secrets")], false, true),
                };

                var categorySizes = categories
                    .Select(c => c.Files.Sum(f => { try { return File.Exists(f) ? new FileInfo(f).Length : 0L; } catch { return 0L; } })
                                 + c.Dirs.Sum(GetDirectorySizeBytes))
                    .ToArray();

                var sizeFormat = GetResourceString("TxtClearAppCacheSizeInfo", "Total size: {0}");
                var dialog = new ConfirmDialog(
                    this,
                    GetResourceString("TxtClearAppCacheTitle", "Clear Application Cache"),
                    GetResourceString("TxtClearAppCacheDialogMsg", "Select what to permanently delete."));
                var restartNotice = GetResourceString("TxtClearCacheRestartRequired", "Restart required: the app will close after clearing.");
                dialog.SetOptions(
                    categories.Select((c, i) => (c.Label, (string?)FormatBytes(categorySizes[i]), c.Default)).ToList(),
                    selected => string.Format(sizeFormat, FormatBytes(categorySizes.Where((_, i) => selected[i]).Sum())),
                    selected => categories.Where((_, i) => selected[i]).Any(c => c.NeedsRestart) ? restartNotice : null);

                var confirmed = await dialog.ShowDialog<bool>(this);
                if (!confirmed) return;

                var chosen = categories.Where((_, i) => dialog.SelectedOptions[i]).ToList();
                if (chosen.Count == 0) return;

                try
                {
                    foreach (var file in chosen.SelectMany(c => c.Files))
                    {
                        if (File.Exists(file))
                            File.Delete(file);
                    }

                    foreach (var dir in chosen.SelectMany(c => c.Dirs))
                    {
                        if (Directory.Exists(dir))
                            Directory.Delete(dir, recursive: true);
                    }

                    if (chosen.Any(c => c.NeedsRestart))
                    {
                        if (chosen.Any(c => c.Files.Contains(settingsFile)))
                        {
                            // Proxy/API credentials live in the OS keyring (or the file fallback),
                            // not config.json, so clear them explicitly with the rest of the settings.
                            foreach (var secretKey in new[]
                            {
                                SecretKeys.ProxyPassword,
                                SecretKeys.SteamGridDBApiKey,
                                SecretKeys.LastCoverSearchApiKey,
                            })
                            {
                                try
                                {
                                    AppServices.ConfigStore.SecretStore.Delete(secretKey);
                                }
                                catch (Exception ex)
                                {
                                    DebugWindow.Log($"[MainWindow] Failed to clear secret '{secretKey}': {ex.Message}");
                                }
                            }
                            _suppressConfigSaveOnClose = true;
                            AppServices.ConfigPersistence.SuppressPersistence();
                        }
                        Close();
                        return;
                    }

                    // Only covers/icons were removed: rebuild the local exe-icon covers (no network) so no
                    // game is left blank, but don't download real covers. Those come back through
                    // "Refresh covers" in the scan dialog or on the next launch, which treats icon covers
                    // as replaceable.
                    Directory.CreateDirectory(Root("Covers"));
                    Directory.CreateDirectory(Root("Icons"));
                    var games = (_allGames != null && _allGames.Count > 0) ? _allGames : _games.ToList();
                    foreach (var game in games)
                    {
                        game.CoverImageUrl = null;
                        game.IconImagePath = null;
                    }
                    RefreshGameLists();

                    // Icons first: icon covers are composed from the same extracted icon files.
                    await ResolveGameIconsAsync(games.ToList());
                    using var semaphore = new SemaphoreSlim(4, 4);
                    await Task.WhenAll(games.Select(async game =>
                    {
                        await semaphore.WaitAsync();
                        try
                        {
                            var key = !string.IsNullOrEmpty(game.AppId) ? game.AppId : game.Name;
                            if (!string.IsNullOrEmpty(key))
                                game.CoverImageUrl = await _metadataService.GetOrCreateIconCoverAsync(game, key);
                        }
                        catch (Exception ex) { DebugWindow.Log($"[MainWindow] Icon cover failed for {game.Name}: {ex.Message}"); }
                        finally { semaphore.Release(); }
                    }));

                    RefreshGameLists();
                    _persistenceService.SaveGames(games);
                }
                catch (Exception ex)
                {
                    await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                        UserErrorFormatter.Format(GetResourceString("TxtCacheClearErrorFormat", "Failed to clear cache: {0}"), ex),
                        isAlert: true).ShowDialog<object>(this);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnClearAppCache_Click));
            }
        }

        private static long GetDirectorySizeBytes(string dir)
        {
            if (!Directory.Exists(dir)) return 0;
            try { return new DirectoryInfo(dir).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length); }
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

        internal async void BtnManageScanSources_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var dialog = new ManageScanSourcesWindow(this, _componentService);
                    await dialog.ShowDialog<bool?>(this);
                }
                catch (Exception ex) { DebugWindow.Log($"[MainWindow] Scan sources dialog failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnManageScanSources_Click));
            }
        }

        internal void TglAnimations_IsCheckedChanged(object sender, RoutedEventArgs e)
        {
            if (_isInitializingLanguage) return;
            if (sender is ToggleSwitch tgl)
            {
                _componentService.Config.AnimationsEnabled = tgl.IsChecked ?? true;
                _componentService.SaveConfiguration();
                UpdateAnimationsState(_componentService.Config.AnimationsEnabled);
            }
        }

        /// <summary>
        /// Purely a visibility switch (see AppConfiguration.ShowExperimentalFeatures) — reveals the
        /// ReShade version selectors in ManageGameWindow, ManageDefaultVersionsWindow, BulkInstallWindow
        /// and the "reshade" section of CacheManagementWindow. Those windows read the config fresh
        /// each time they're opened/populated, so no live refresh is needed here.
        /// </summary>
        internal void TglExperimentalFeatures_IsCheckedChanged(object sender, RoutedEventArgs e)
        {
            if (_isInitializingLanguage) return;
            if (sender is ToggleSwitch tgl)
            {
                _componentService.Config.ShowExperimentalFeatures = tgl.IsChecked ?? false;
                _componentService.SaveConfiguration();
            }
        }

        internal void CmbRenderingMode_SelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (_isInitializingLanguage) return;
            if (sender is not ComboBox cmb || cmb.SelectedItem is not ComboBoxItem item) return;

            var preference = item.Tag?.ToString() ?? "hardware";
            _componentService.Config.RenderingModePreference = preference;

            // Any explicit choice here is deliberate, so it clears the auto-switched-after-crashes
            // state — a fresh "Hardware" pick should judge the current driver on its own merits
            // again, not skip straight back to software because of a streak that predates this.
            _componentService.Config.ForcedSoftwareRenderingActive = false;
            _componentService.Config.UncleanShutdownStreak = 0;

            _componentService.SaveConfiguration();

            var txtNotice = this.FindControl<TextBlock>("TxtRenderingModeAutoNotice");
            if (txtNotice != null) txtNotice.IsVisible = false;
        }

        internal async void BtnManageDefaultVersions_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var dialog = new ManageDefaultVersionsWindow(this, _componentService);
                    await dialog.ShowDialog<bool?>(this);
                }
                catch (Exception ex) { DebugWindow.Log($"[MainWindow] Default versions dialog failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnManageDefaultVersions_Click));
            }
        }

        private void PopulateDefaultGpuComboBox()
        {
            var cmb = this.FindControl<ComboBox>("CmbDefaultGpu");
            if (cmb == null) return;

            cmb.Items.Clear();

            var autoItem = new ComboBoxItem { Content = "Auto (Recommended)", Tag = "auto" };
            cmb.Items.Add(autoItem);

            if (OperatingSystem.IsLinux() && _gpuService is LinuxGpuDetectionService linuxGpu)
            {
                // Linux detection shells out to lspci/nvidia-smi; use the task-based helper so the
                // UI thread is not blocked while the GPU probe runs.
                SafeFireAndForget.Run(() => PopulateDefaultGpuComboBoxAsync(cmb, linuxGpu),
                    context: nameof(PopulateDefaultGpuComboBox));
                ApplyDefaultGpuSelection(cmb);
                return;
            }

            if (_gpuService != null)
                AddDefaultGpuItems(cmb, _gpuService.DetectGPUs());
            ApplyDefaultGpuSelection(cmb);
        }

        private async Task PopulateDefaultGpuComboBoxAsync(ComboBox cmb, LinuxGpuDetectionService gpuService)
        {
#pragma warning disable CA1416 // Caller only invokes this on Linux (see PopulateDefaultGpuComboBox).
            var gpus = await gpuService.DetectGPUsAsync();
#pragma warning restore CA1416
            if (!ReferenceEquals(this.FindControl<ComboBox>("CmbDefaultGpu"), cmb))
                return;
            AddDefaultGpuItems(cmb, gpus);
            ApplyDefaultGpuSelection(cmb);
        }

        private static void AddDefaultGpuItems(ComboBox cmb, GpuInfo[] gpus)
        {
            foreach (var gpu in gpus)
            {
                var label = $"{gpu.Vendor} - {gpu.Name}";
                var id = GpuSelectionHelper.BuildGpuId(gpu);
                cmb.Items.Add(new ComboBoxItem { Content = label, Tag = id });
            }
        }

        private void ApplyDefaultGpuSelection(ComboBox cmb)
        {
            var saved = _componentService.Config.DefaultGpuId;
            cmb.SelectedIndex = 0;
            if (!string.IsNullOrEmpty(saved))
            {
                for (int i = 1; i < cmb.Items.Count; i++)
                {
                    if ((cmb.Items[i] as ComboBoxItem)?.Tag?.ToString() == saved)
                    {
                        cmb.SelectedIndex = i;
                        break;
                    }
                }
            }
        }

        internal void CmbDefaultGpu_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializingLanguage) return;
            if (sender is ComboBox cmb && cmb.SelectedItem is ComboBoxItem item)
            {
                var id = item.Tag?.ToString();
                _componentService.Config.DefaultGpuId = (id == "auto") ? null : id;
                _componentService.SaveConfiguration();
                _lastDetectedGpu = null;
                SafeFireAndForget.Run(() => LoadGpuInfoAsync(), context: nameof(CmbDefaultGpu_SelectionChanged));
            }
        }

        internal void TxtSteamGridApiKey_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is not TextBox textBox) return;

            var newKey = (textBox.Text ?? string.Empty).Trim();
            if (!string.Equals(_componentService.Config.SteamGridDBApiKey, newKey, StringComparison.Ordinal))
            {
                _componentService.Config.SteamGridDBApiKey = newKey;
                _componentService.SaveConfiguration();
            }
        }

        internal async void BtnSaveSteamGridApiKey_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var txtSteamGridApiKey = this.FindControl<TextBox>("TxtSteamGridApiKey");
                var key = txtSteamGridApiKey?.Text?.Trim();

                if (string.IsNullOrWhiteSpace(key))
                {
                    ShowToast(GetResourceString("TxtInvalidSteamGridApiKeyToast", "Please enter a valid SteamGridDB API key."));
                    SafeFireAndForget.Run(() => HideToastAfterAsync(3500), context: nameof(BtnSaveSteamGridApiKey_Click));
                    return;
                }

                var lastSearchKey = _componentService.Config.LastCoverSearchApiKey?.Trim();
                bool keyChanged = !string.Equals(lastSearchKey, key, StringComparison.Ordinal);

                if (txtSteamGridApiKey != null) txtSteamGridApiKey.Text = key;
                _componentService.Config.SteamGridDBApiKey = key;
                _componentService.SaveConfiguration();

                var btn = sender as Button;
                if (btn != null) btn.IsEnabled = false;
                try
                {
                    await RunRefreshCoversAsync(forceRetrySentinels: keyChanged);
                }
                finally
                {
                    if (btn != null) btn.IsEnabled = true;
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnSaveSteamGridApiKey_Click));
            }
        }

        internal async void BtnManageProxy_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var proxyWindow = new ProxySettingsWindow(this, _componentService);
                    await proxyWindow.ShowDialog<object>(this);
                }
                catch (Exception ex) { DebugWindow.Log($"[MainWindow] Proxy settings dialog failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnManageProxy_Click));
            }
        }

        internal async void BtnSteamGridApiGuide_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var guideWindow = new SteamGridApiGuideWindow(this);
                    await guideWindow.ShowDialog(this);
                }
                catch (Exception ex) { DebugWindow.Log($"[MainWindow] SteamGrid guide dialog failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnSteamGridApiGuide_Click));
            }
        }

        internal void SettingsBackground_PointerPressed(object? sender, PointerPressedEventArgs e)
        {
            if (e.Source is not Visual visual)
                return;

            if (visual.FindAncestorOfType<TextBox>() != null)
                return;
            if (visual.FindAncestorOfType<Button>() != null)
                return;
            if (visual.FindAncestorOfType<ComboBox>() != null)
                return;
            if (visual.FindAncestorOfType<ToggleSwitch>() != null)
                return;

            var focusManager = TopLevel.GetTopLevel(this)?.FocusManager;
            focusManager?.ClearFocus();
        }

        internal void SettingsWrap_SizeChanged(object? sender, SizeChangedEventArgs e)
        {
            if (sender is not WrapPanel wrap) return;
            ApplySettingsCardWidths(wrap, e.NewSize.Width);
        }

        private void ApplySettingsCardWidths(WrapPanel wrap, double availableWidth)
        {
            // Sidebar is 68px + 24px margin on each side = 116px total chrome
            const double gutter = 48.0;
            const double threshold = 760.0;
            const double halfGap = 16.0; // gap between two cards

            double cardWidth = availableWidth >= threshold
                ? Math.Max(300.0, (availableWidth - gutter - halfGap) / 2.0)
                : availableWidth - gutter;

            foreach (var child in wrap.Children)
            {
                if (child is Border border)
                    border.Width = cardWidth;
            }
        }

        private void UpdateAnimationsState(bool enabled)
        {
            var duration = enabled ? TimeSpan.FromMilliseconds(180) : TimeSpan.Zero;

            // Update main view transitions
            foreach (var viewName in _viewNames)
            {
                var grid = this.FindControl<Grid>(viewName);
                if (grid?.Transitions != null)
                {
                    grid.Transitions.Clear();
                    if (enabled)
                    {
                        grid.Transitions.Add(new Avalonia.Animation.DoubleTransition
                        {
                            Property = Visual.OpacityProperty,
                            Duration = duration,
                            Easing = new Avalonia.Animation.Easings.CubicEaseOut()
                        });
                    }
                }
            }
        }
    }
}
