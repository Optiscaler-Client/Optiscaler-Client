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
        internal async void BtnScan_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var prompt = new InitialScanPromptWindow(this, _componentService, isFirstTime: false);
                    var options = await prompt.ShowDialog<InitialScanOptions?>(this);
                    if (options == null)
                        return;

                    if (options.RefreshCoversOnly)
                    {
                        await RunRefreshCoversAsync(forceRetrySentinels: false);
                        return;
                    }

                    _componentService.Config.ScanSources = options.ScanSources;
                    _componentService.Config.ScanDriveRoots = options.DriveRoots;
                    _componentService.Config.HasCompletedInitialScan = true;
                    _componentService.SaveConfiguration();

                    await RunScanAsync(options.UpscalerFilter);
                }
                catch (Exception ex) { DebugWindow.Log($"[MainWindow] Scan failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnScan_Click));
            }
        }

        private async Task RunRefreshCoversAsync(bool forceRetrySentinels = false)
        {
            if (_btnScan != null) _btnScan.IsEnabled = false;

            try
            {
                var targetGames = (_allGames != null && _allGames.Count > 0) ? _allGames : _games.ToList();

                if (targetGames.Count == 0)
                {
                    ShowToast(GetResourceString("TxtNoGamesFound", "No games found to update."));
                    SafeFireAndForget.Run(() => HideToastAfterAsync(3000), context: nameof(RunRefreshCoversAsync));
                    return;
                }

                // Clear broken paths pointing to non-existent local files
                foreach (var game in targetGames)
                {
                    if (!string.IsNullOrEmpty(game.CoverImageUrl) &&
                        !game.CoverImageUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase) &&
                        !File.Exists(game.CoverImageUrl))
                    {
                        game.CoverImageUrl = null;
                    }
                }

                // Sync API key from the UI text box only if it has a value —
                // if the control isn't visible/initialized its Text is empty and we must NOT
                // overwrite the already-persisted key with an empty string.
                var txtSteamGridApiKey = this.FindControl<TextBox>("TxtSteamGridApiKey");
                if (txtSteamGridApiKey != null)
                {
                    var uiKey = (txtSteamGridApiKey.Text ?? string.Empty).Trim();
                    if (!string.IsNullOrEmpty(uiKey) &&
                        !string.Equals(uiKey, _componentService.Config.SteamGridDBApiKey, StringComparison.Ordinal))
                    {
                        _componentService.Config.SteamGridDBApiKey = uiKey;
                        _componentService.SaveConfiguration();
                    }
                }

                var currentApiKey = _componentService.Config.SteamGridDBApiKey?.Trim() ?? string.Empty;
                var lastApiKey = _componentService.Config.LastCoverSearchApiKey?.Trim() ?? string.Empty;
                bool apiKeyChanged = !string.Equals(currentApiKey, lastApiKey, StringComparison.Ordinal);

                // If the user configured/changed an API key since the last cover search, or forced retry,
                // clear all stale sentinels so covers can be retried with the new key!
                if (apiKeyChanged || forceRetrySentinels)
                {
                    _metadataService.DeleteAllSentinels();
                    _componentService.Config.LastCoverSearchApiKey = currentApiKey;
                    _componentService.SaveConfiguration();
                    forceRetrySentinels = true;
                }

                bool hasApiKey = !string.IsNullOrWhiteSpace(currentApiKey);

                var gamesWithoutCovers = targetGames
                    .Where(g => string.IsNullOrEmpty(g.CoverImageUrl) ||
                                GameMetadataService.IsIconCover(g.CoverImageUrl) ||
                                g.CoverImageUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase) ||
                                !File.Exists(g.CoverImageUrl))
                    .ToList();

                if (gamesWithoutCovers.Count == 0)
                {
                    ShowToast(GetResourceString("TxtAllCoversAvailableToast", "All game covers are already available."));
                    SafeFireAndForget.Run(() => HideToastAfterAsync(3500), context: nameof(RunRefreshCoversAsync));
                    return;
                }

                // If no API key is configured and all missing games already have a sentinel (already tried with Steam and failed),
                // prompt the user to configure an API key in Settings rather than stating all covers are available.
                if (!hasApiKey && gamesWithoutCovers.All(g =>
                {
                    var key = !string.IsNullOrEmpty(g.AppId) ? g.AppId : g.Name;
                    return !string.IsNullOrEmpty(key) && _metadataService.HasSentinel(key);
                }))
                {
                    ShowToast(GetResourceString("TxtMissingCoversConfigureApiKeyToast", "Missing covers: configure a SteamGridDB API key in Settings."));
                    SafeFireAndForget.Run(() => HideToastAfterAsync(6500), context: nameof(RunRefreshCoversAsync));
                    return;
                }

                // Always delete sentinels for games without covers so they get a fresh retry.
                // (Sentinels exist to avoid hammering APIs on startup, not to permanently block manual refresh.)
                foreach (var game in gamesWithoutCovers)
                {
                    var key = !string.IsNullOrEmpty(game.AppId) ? game.AppId : game.Name;
                    if (!string.IsNullOrEmpty(key))
                        _metadataService.DeleteSentinel(key);
                }

                var missing = gamesWithoutCovers.ToList();

                var fetchingCoversFormat = GetResourceString("TxtFetchingCoversFormat", "Fetching covers: {0}/{1}...");
                ShowToast(string.Format(fetchingCoversFormat, 0, missing.Count), showProgress: true, progressPercent: 0);

                var completed = 0;
                var total = missing.Count;
                using var sem = new SemaphoreSlim(6, 6);
                var tasks = missing.Select(game =>
                {
                    var key = !string.IsNullOrEmpty(game.AppId) ? game.AppId : game.Name;
                    return Task.Run(async () =>
                    {
                        await sem.WaitAsync();
                        try
                        {
                            var folderName = !string.IsNullOrWhiteSpace(game.InstallPath)
                                ? System.IO.Path.GetFileName(game.InstallPath.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar))
                                : null;
                            var newCover = await _metadataService.FetchAndCacheCoverImageAsync(game.Name, key, fallbackName: folderName, game: game);
                            if (!string.IsNullOrEmpty(newCover))
                            {
                                game.CoverImageUrl = newCover;
                            }
                        }
                        finally
                        {
                            sem.Release();
                            var done = Interlocked.Increment(ref completed);
                            var pct = (double)done / total * 100.0;
                            var msg = string.Format(fetchingCoversFormat, done, total);
                            Dispatcher.UIThread.Post(() =>
                            {
                                UpdateToastProgress(msg, pct);
                            });
                        }
                    });
                }).ToList();

                await Task.WhenAll(tasks);

                _persistenceService.SaveGames(targetGames);
                ApplyFilter(_txtSearch?.Text);

                var found = missing.Count(g => !string.IsNullOrEmpty(g.CoverImageUrl) && !GameMetadataService.IsIconCover(g.CoverImageUrl));
                var stillMissing = targetGames.Count(g => string.IsNullOrEmpty(g.CoverImageUrl) || GameMetadataService.IsIconCover(g.CoverImageUrl) || !File.Exists(g.CoverImageUrl));

                if (!hasApiKey && stillMissing > 0)
                {
                    ShowToast(GetResourceString("TxtMissingCoversConfigureApiKeyToast", "Missing covers: configure a SteamGridDB API key in Settings."));
                    SafeFireAndForget.Run(() => HideToastAfterAsync(6500), context: nameof(RunRefreshCoversAsync));
                }
                else
                {
                    ShowToast(string.Format(GetResourceString("TxtCoverRefreshToastFmt", "Cover refresh complete — {0}/{1} covers found."), found, missing.Count));
                    SafeFireAndForget.Run(() => HideToastAfterAsync(3500), context: nameof(RunRefreshCoversAsync));
                }
            }
            catch (Exception ex)
            {
                HideToast();
                await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                    UserErrorFormatter.Describe(ex)).ShowDialog<object>(this);
            }
            finally
            {
                if (_btnScan != null) _btnScan.IsEnabled = true;
            }
        }

        private async Task RunScanAsync(UpscalerFilterMode upscalerFilter = UpscalerFilterMode.ShowAll)
        {
            if (_btnScan != null) _btnScan.IsEnabled = false;
            if (_overlayScanning != null) _overlayScanning.IsVisible = true;

            try
            {
                List<Game> scanResults;
                if (_scannerService != null)
                {
                    var allowedDrives = _componentService.Config.ScanDriveRoots;
                    scanResults = await _scannerService.ScanAllGamesAsync(
                        _componentService.Config.ScanSources,
                        (allowedDrives != null && allowedDrives.Count > 0) ? allowedDrives : null);
                }
                else
                {
                    scanResults = new List<Game>();
                }

                var manualGames = _allGames.Where(g => g.Platform == GamePlatform.Manual).ToList();

                var existingGames = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
                foreach (var g in _allGames)
                {
                    if (!string.IsNullOrEmpty(g.InstallPath) && !existingGames.ContainsKey(g.InstallPath))
                    {
                        existingGames[g.InstallPath] = g;
                    }
                }

                var newAllGames = new List<Game>();

                foreach (var manualGame in manualGames)
                {
                    _analyzerService.AnalyzeGame(manualGame);
                    newAllGames.Add(manualGame);
                }

                foreach (var scannedGame in scanResults)
                {
                    if (!newAllGames.Any(g => g.InstallPath.Equals(scannedGame.InstallPath, StringComparison.OrdinalIgnoreCase)))
                    {
                        bool lacksUpscaler = !scannedGame.HasUpscaler;

                        // SkipWithoutUpscaler: do not add the game at all
                        if (upscalerFilter == UpscalerFilterMode.SkipWithoutUpscaler && lacksUpscaler)
                            continue;

                        if (existingGames.TryGetValue(scannedGame.InstallPath, out var existing))
                        {
                            if (!string.IsNullOrWhiteSpace(existing.Name))
                            {
                                scannedGame.Name = existing.Name;
                            }

                            if (!string.IsNullOrEmpty(existing.CoverImageUrl) &&
                                !existing.CoverImageUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase) &&
                                File.Exists(existing.CoverImageUrl))
                            {
                                scannedGame.CoverImageUrl = existing.CoverImageUrl;
                            }

                            scannedGame.IconImagePath = existing.IconImagePath;
                        }

                        // HideWithoutUpscaler: add the game but mark it hidden
                        if (upscalerFilter == UpscalerFilterMode.HideWithoutUpscaler && lacksUpscaler)
                            scannedGame.IsHidden = true;

                        newAllGames.Add(scannedGame);
                    }
                }

                _allGames = newAllGames;
                _hasScanned = true;
                ApplyFilter(_txtSearch?.Text);
                SafeFireAndForget.Run(() => ResolveGameIconsAsync(_allGames.ToList()), context: nameof(RunScanAsync));

                if (_overlayScanning != null) _overlayScanning.IsVisible = false;
                if (_btnScan != null) _btnScan.IsEnabled = true;

                var gamesNeedingCovers = _allGames
                    .Where(g =>
                    {
                        var needsCover = string.IsNullOrEmpty(g.CoverImageUrl) ||
                                        GameMetadataService.IsIconCover(g.CoverImageUrl) ||
                                        g.CoverImageUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase) ||
                                        !File.Exists(g.CoverImageUrl);

                        if (!needsCover) return false;

                        var key = !string.IsNullOrEmpty(g.AppId) ? g.AppId : g.Name;
                        if (!string.IsNullOrEmpty(key) && _metadataService.HasSentinel(key) &&
                            (GameMetadataService.IsIconCover(g.CoverImageUrl) || _metadataService.HasNoIconMarker(key)))
                        {
                            return false;
                        }

                        return true;
                    })
                    .ToList();

                if (gamesNeedingCovers.Count > 0)
                {
                    foreach (var g in gamesNeedingCovers)
                    {
                        if (!string.IsNullOrEmpty(g.CoverImageUrl) && !File.Exists(g.CoverImageUrl))
                        {
                            g.CoverImageUrl = null;
                        }
                    }

                    var fetchingCoversFormat = GetResourceString("TxtFetchingCoversFormat", "Fetching covers: {0}/{1}...");
                    ShowToast(string.Format(fetchingCoversFormat, 0, gamesNeedingCovers.Count),
                              showProgress: true, progressPercent: 0);

                    var completed = 0;
                    var total = gamesNeedingCovers.Count;
                    using var coverSemaphore = new SemaphoreSlim(6, 6);
                    var coverTasks = gamesNeedingCovers.Select(game =>
                    {
                        var appIdKey = !string.IsNullOrEmpty(game.AppId) ? game.AppId : game.Name;
                        return Task.Run(async () =>
                        {
                            await coverSemaphore.WaitAsync();
                            try
                            {
                                var folderName = !string.IsNullOrWhiteSpace(game.InstallPath)
                                    ? System.IO.Path.GetFileName(game.InstallPath.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar))
                                    : null;
                                var newCover = await _metadataService.FetchAndCacheCoverImageAsync(game.Name, appIdKey, fallbackName: folderName, game: game);
                                if (!string.IsNullOrEmpty(newCover))
                                {
                                    game.CoverImageUrl = newCover;
                                }
                            }
                            finally
                            {
                                coverSemaphore.Release();
                                var done = System.Threading.Interlocked.Increment(ref completed);
                                var pct = (double)done / total * 100.0;
                                var msg = string.Format(fetchingCoversFormat, done, total);
                                Dispatcher.UIThread.Post(() =>
                                {
                                    UpdateToastProgress(msg, pct);
                                });
                            }
                        });
                    }).ToList();

                    await Task.WhenAll(coverTasks);

                    _persistenceService.SaveGames(_allGames);

                    Dispatcher.UIThread.Post(() =>
                    {
                        HideToast();
                        RefreshGameLists();

                        bool hasApiKey = !string.IsNullOrWhiteSpace(_componentService.Config.SteamGridDBApiKey);
                        var stillMissing = _allGames.Count(g => string.IsNullOrEmpty(g.CoverImageUrl) || GameMetadataService.IsIconCover(g.CoverImageUrl) || !File.Exists(g.CoverImageUrl));

                        if (!hasApiKey && stillMissing > 0)
                        {
                            ShowToast(GetResourceString("TxtMissingCoversConfigureApiKeyToast", "Missing covers: configure a SteamGridDB API key in Settings."));
                            SafeFireAndForget.Run(() => HideToastAfterAsync(6500), context: nameof(RunScanAsync));
                        }
                    });
                }
                else
                {
                    _persistenceService.SaveGames(_allGames);
                }
            }
            catch (Exception ex)
            {
                HideToast();
                await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                    UserErrorFormatter.Describe(ex)).ShowDialog<object>(this);
            }
            finally
            {
                if (_btnScan != null) _btnScan.IsEnabled = true;
                if (_overlayScanning != null) _overlayScanning.IsVisible = false;
            }
        }

        internal async void BtnAddManual_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var files = await this.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                    {
                        Title = GetResourceString("TxtSelectExe", "Select Game Executable"),
                        AllowMultiple = false,
                        FileTypeFilter = new List<FilePickerFileType>
                        {
                            new FilePickerFileType("Executable Files (*.exe)")
                            {
                                Patterns = new List<string> { "*.exe" }
                            }
                        }
                    });

                    if (files != null && files.Count > 0)
                    {
                        var filePath = files[0].Path.LocalPath;
                        var fileName = System.IO.Path.GetFileNameWithoutExtension(filePath);
                        var installDir = System.IO.Path.GetDirectoryName(filePath) ?? "";

                        var newGame = new Game
                        {
                            Name = fileName,
                            InstallPath = installDir,
                            ExecutablePath = filePath,
                            Platform = GamePlatform.Manual,
                            AppId = "Manual_" + Guid.NewGuid().ToString().Substring(0, 8)
                        };

                        _analyzerService.AnalyzeGame(newGame);
                        newGame.CoverImageUrl = await _metadataService.FetchAndCacheCoverImageAsync(newGame.Name, newGame.AppId);
                        var folderName = !string.IsNullOrWhiteSpace(newGame.InstallPath)
                            ? System.IO.Path.GetFileName(newGame.InstallPath.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar))
                            : null;
                        newGame.CoverImageUrl = await _metadataService.FetchAndCacheCoverImageAsync(newGame.Name, newGame.AppId, fallbackName: folderName, game: newGame);
                        newGame.IconImagePath = await _metadataService.GetOrExtractIconAsync(newGame);

                        _allGames.Insert(0, newGame);
                        ApplyFilter(_txtSearch?.Text);
                        _persistenceService.SaveGames(_allGames);

                        RefreshGameLists();
                        UpdateEmptyLibraryState();
                    }
                }
                catch (Exception ex)
                {
                    await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                        UserErrorFormatter.Describe(ex), isAlert: true).ShowDialog<object>(this);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnAddManual_Click));
            }
        }

        internal async void BtnBulkInstall_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    if (_allGames.Count == 0)
                    {
                        await new ConfirmDialog(
                            this,
                            GetResourceString("TxtNoGames", "No Games"),
                            GetResourceString("TxtNoGamesFound", "No games found. Please scan for games first."),
                            isAlert: true
                        ).ShowDialog<bool>(this);
                        return;
                    }

                    var installService = AppServices.Installations;
                    var bulkWindow = new BulkInstallWindow(_componentService, installService, _allGames.ToList(), owner: this);
                    await bulkWindow.ShowDialog<object>(this);

                    // Persist state and refresh game list after bulk install
                    _persistenceService.SaveGames(_allGames);
                    GameAnalyzerService.FlushCacheToDisk();
                    RefreshGameLists();
                }
                catch (Exception ex) { DebugWindow.Log($"[MainWindow] Bulk install dialog failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnBulkInstall_Click));
            }
        }

        internal async void BtnManage_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    if (sender is Button button && button.DataContext is Game selectedGame)
                    {
                        var manageWindow = new ManageGameWindow(this, selectedGame);
                        await manageWindow.ShowDialog<object>(this);

                        var index = _allGames.IndexOf(selectedGame);
                        if (index != -1)
                        {
                            _allGames[index] = selectedGame;
                            _persistenceService.SaveGames(_allGames);
                            GameAnalyzerService.FlushCacheToDisk();
                        }

                        RefreshGameLists();
                    }
                }
                catch (Exception ex) { DebugWindow.Log($"[MainWindow] Manage game dialog failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnManage_Click));
            }
        }

        internal void BtnFastInstall_Loaded(object? sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.DataContext is Game game)
            {
                UpdateFastInstallButton(button, game);
            }
        }

        private void UpdateFastInstallButton(Button button, Game game)
        {
            // "danielblnc mod only" never installs OptiScaler, so IsOptiscalerInstalled alone would
            // never flip this button to Uninstall for it — check its own installed flag too.
            bool danielModOnlyInstalled = game.IsDlssNrOnAmdInstalled && game.InstalledDlssNrOnAmdMode == "daniel-only";
            if (game.IsOptiscalerInstalled || danielModOnlyInstalled)
            {
                button.Content = GetResourceString("TxtQuickUninstall", "🗑️ Quick Uninstall");
                button.Foreground = this.FindResource("BrAccentWarm") as IBrush ?? Brushes.Orange;
            }
            else
            {
                button.Content = GetResourceString("TxtQuickInstall", "✦ Quick Install");
                button.Foreground = this.FindResource("BrAccent") as IBrush ?? Brushes.Purple;
            }
        }

        private void SetQuickInstallLoading(Button button)
        {
            bool isGridButton = string.Equals(button.Name, "BtnFastInstallGrid", StringComparison.Ordinal);

            if (!_quickInstallOriginalMinWidths.ContainsKey(button))
            {
                _quickInstallOriginalMinWidths[button] = button.MinWidth;
            }

            var minWidth = button.Bounds.Width;
            if (minWidth <= 0) minWidth = isGridButton ? 128 : 140;
            button.MinWidth = Math.Max(button.MinWidth, minWidth);

            var spinner = new ProgressBar
            {
                IsIndeterminate = true,
                Width = 26,
                Height = 6,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Background = Brushes.Transparent
            };

            var dot1 = new Ellipse { Width = 5, Height = 5, Fill = this.FindResource("BrAccent") as IBrush ?? Brushes.Purple, Margin = new Thickness(2, 0) };
            var dot2 = new Ellipse { Width = 5, Height = 5, Fill = this.FindResource("BrAccent") as IBrush ?? Brushes.Purple, Margin = new Thickness(2, 0) };
            var dot3 = new Ellipse { Width = 5, Height = 5, Fill = this.FindResource("BrAccent") as IBrush ?? Brushes.Purple, Margin = new Thickness(2, 0) };

            var t1 = new Avalonia.Media.TranslateTransform();
            var t2 = new Avalonia.Media.TranslateTransform();
            var t3 = new Avalonia.Media.TranslateTransform();
            dot1.RenderTransform = t1;
            dot2.RenderTransform = t2;
            dot3.RenderTransform = t3;

            var dots = new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };
            dots.Children.Add(dot1);
            dots.Children.Add(dot2);
            dots.Children.Add(dot3);

            var stack = new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal,
                Spacing = isGridButton ? 6 : 8,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };

            if (isGridButton)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = "✦",
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    Foreground = this.FindResource("BrAccent") as IBrush ?? Brushes.Purple
                });
            }
            else
            {
                stack.Children.Add(new TextBlock
                {
                    Text = "✦",
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    Foreground = this.FindResource("BrAccent") as IBrush ?? Brushes.Purple
                });
            }
            stack.Children.Add(dots);

            button.Content = stack;
            // Don't set IsEnabled = false (styles make it very transparent);
            // make it non-interactive via hit testing and keep full opacity so animation remains visible.
            button.IsHitTestVisible = false;
            button.Opacity = 1.0;
            button.Foreground = this.FindResource("BrTextSecondary") as IBrush ?? Brushes.Gray;

            if (_quickInstallDotTimers.TryGetValue(button, out var existing))
            {
                existing.Stop();
            }

            _quickInstallDotPhases[button] = 0;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
            timer.Tick += (s, e) =>
            {
                if (!_quickInstallDotPhases.ContainsKey(button)) return;
                _quickInstallDotPhases[button] += 0.25;
                var phase = _quickInstallDotPhases[button];
                const double amplitude = 6;
                const double phaseOffset = Math.PI * 2 / 3;
                t1.Y = -amplitude * Math.Max(0, Math.Sin(phase));
                t2.Y = -amplitude * Math.Max(0, Math.Sin(phase + phaseOffset));
                t3.Y = -amplitude * Math.Max(0, Math.Sin(phase + phaseOffset * 2));
            };
            _quickInstallDotTimers[button] = timer;
            timer.Start();
        }

        private void ClearQuickInstallLoading(Button button, Game game)
        {
            // Restore interactivity and visual state
            button.IsHitTestVisible = true;
            button.Opacity = 1.0;
            UpdateFastInstallButton(button, game);

            if (_quickInstallDotTimers.TryGetValue(button, out var timer))
            {
                timer.Stop();
                _quickInstallDotTimers.Remove(button);
            }
            _quickInstallDotPhases.Remove(button);

            if (_quickInstallOriginalMinWidths.TryGetValue(button, out var originalMinWidth))
            {
                button.MinWidth = originalMinWidth;
                _quickInstallOriginalMinWidths.Remove(button);
            }
        }

        internal async void BtnFastInstall_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                if (sender is not Button button || button.DataContext is not Game selectedGame) return;
                try
                {
                    // Always refresh install state from disk before deciding install/uninstall path.
                    GameAnalyzerService.InvalidateCacheForPath(selectedGame.InstallPath);
                    _analyzerService.AnalyzeGame(selectedGame, forceRefresh: true);

                    if (selectedGame.IsOptiscalerInstalled)
                    {
                        if (!await QuickUninstallAsync(selectedGame)) return;
                    }
                    else if (selectedGame.IsDlssNrOnAmdInstalled && selectedGame.InstalledDlssNrOnAmdMode == "daniel-only")
                    {
                        if (!await QuickUninstallDanielModAsync(selectedGame)) return;
                    }
                    else
                    {
                        await QuickInstallAsync(selectedGame, button);
                    }
                }
                catch (Exception ex)
                {
                    await new ConfirmDialog(
                        this,
                        GetResourceString("TxtError", "Error"),
                        UserErrorFormatter.Describe(ex),
                        isAlert: true
                    ).ShowDialog<bool>(this);
                }
                finally
                {
                    ClearQuickInstallLoading(button, selectedGame);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnFastInstall_Click));
            }
        }

        private async Task QuickInstallAsync(Game selectedGame, Button button)
        {
            // Locked in before any dialog so a second click cannot re-enter while one is paused.
            SetQuickInstallLoading(button);

            if (!await ConfirmQuickInstallAntiCheatAsync(selectedGame)) return;

            var (proceed, modeBBridge) = await TryQuickSetupNrDefaultAsync(selectedGame);
            if (!proceed) return;

            var versionToInstall = await ResolveQuickInstallVersionAsync();
            if (versionToInstall == null) return;
            if (!await DownloadQuickInstallOptiScalerAsync(versionToInstall)) return;

            var result = await PrepareAndInstallOptiScalerAsync(selectedGame, versionToInstall, modeBBridge);
            if (result == null) return;

            await InstallQuickExtrasAsync(selectedGame, result);
            var patcherVersion = await InstallQuickOptiPatcherAsync(selectedGame, result.GameDir);
            await InstallQuickXeFGUnlockAsync(selectedGame, result.GameDir);
            await ApplyQuickPostInstallSettingsAsync(selectedGame, versionToInstall, result);
            await ApplyQuickBridgeAsync(selectedGame, result, modeBBridge);
            await FinishQuickInstallAsync(selectedGame, versionToInstall, result, patcherVersion);
        }

        /// <summary>Values produced by the core quick-install step and consumed by the add-on steps.</summary>
        private sealed class QuickInstallResult
        {
            public string? GameDir { get; init; }
            public GpuInfo? PreferredGpu { get; init; }
            public bool IsRdna4 { get; init; }
            public bool IsRdna2 { get; init; }
            public string InjectionMethod { get; init; } = "dxgi.dll";
            public string? FakenvapiVersion { get; init; }
            public string? NukemFGVersion { get; init; }
        }

        private async Task<bool> QuickUninstallAsync(Game selectedGame)
        {
            // Mode B (daniel-and-opti): the mod has its own manifest, never touched by
            // UninstallOptiScaler below — restore it first, while OptiScaler's manifest
            // still exists (RestoreFromManifest's shared-file check relies on it), mirroring
            // ManageGameWindow.BtnConfirmUninstallYes_Click. Otherwise the mod's setup.exe/
            // nvngx/weights/proxy DLL are left behind and IsDlssNrOnAmdInstalled never
            // clears, permanently stuck NotApplicable in InstallForQuickPathAsync — every
            // later Quick Install on this game then silently falls back to plain OptiScaler.
            if (selectedGame.IsDlssNrOnAmdInstalled && selectedGame.InstalledDlssNrOnAmdMode == "daniel-and-opti")
            {
                var danielGameDir = AppServices.Installations.DetermineInstallDirectory(selectedGame);
                if (danielGameDir != null)
                {
                    // AMD-NR-bridge first: it restores the OptiScaler.ini values it changed.
                    AmdNrBridgeService.RemoveFromGame(selectedGame, danielGameDir);
                    if (_platform.IsWindows())
                        AppViewServices.CreateDlssNrService().RestoreFromManifest(danielGameDir);
                    else if (!await LinuxNrInstallHelper.UninstallAsync(this, selectedGame, danielGameDir))
                        return false; // the fork refused — nothing was removed, error already shown
                }
                selectedGame.IsDlssNrOnAmdInstalled = false;
                selectedGame.DlssNrOnAmdVersion = null;
                selectedGame.InstalledDlssNrOnAmdMode = null;
            }

            // Uninstall OptiScaler directly without confirmation
            var installService = AppServices.Installations;
            var uninstallResult = installService.UninstallOptiScaler(selectedGame);

            // Update game status
            selectedGame.IsOptiscalerInstalled = false;
            selectedGame.OptiscalerVersion = null;

            // Refresh UI
            RefreshGameLists();

            _persistenceService.SaveGames(_allGames);
            GameAnalyzerService.FlushCacheToDisk();

            // Mirrors ManageGameWindow.BtnConfirmUninstallYes_Click: files that could be
            // native to the game (e.g. a DLL OptiScaler swapped at runtime while the user
            // switched upscalers in-game, never touched at install time so there's no
            // backup to restore) are deliberately left behind rather than guessed-deleted.
            // This quick-uninstall path used to discard that info entirely, so the folder
            // looked silently "dirty" with no explanation.
            if (uninstallResult.RemainingSensitiveFiles.Count > 0)
            {
                var remainingTitle = GetResourceString("TxtOptiUninstallResidueTitle", "OptiScaler Uninstalled");
                var remainingFormat = GetResourceString("TxtOptiUninstallResidueMsg",
                    "OptiScaler was uninstalled, but {0} file(s) that could belong to the game were left behind as a precaution:\n\n{1}\n\nIf you're sure the game didn't ship these, use \"Folder Cleanup\" to remove them.");
                var fileList = string.Join("\n", uninstallResult.RemainingSensitiveFiles.Select(f => $"• {f}"));
                var remainingMsg = string.Format(remainingFormat, uninstallResult.RemainingSensitiveFiles.Count, fileList);
                await new ConfirmDialog(this, remainingTitle, remainingMsg).ShowDialog<object>(this);
            }

            return true;
        }

        private async Task<bool> QuickUninstallDanielModAsync(Game selectedGame)
        {
            // Standalone mod, no OptiScaler involved — mirrors
            // ManageGameWindow.UninstallDanielModOnly (CmbSetupNr's "none" case / the
            // dedicated "Uninstall mod" button there).
            var danielGameDir = AppServices.Installations.DetermineInstallDirectory(selectedGame);
            if (danielGameDir != null)
            {
                if (_platform.IsWindows())
                    AppViewServices.CreateDlssNrService().RestoreFromManifest(danielGameDir);
                else if (!await LinuxNrInstallHelper.UninstallAsync(this, selectedGame, danielGameDir))
                    return false; // the fork refused — nothing was removed, error already shown
            }

            selectedGame.IsDlssNrOnAmdInstalled = false;
            selectedGame.DlssNrOnAmdVersion = null;
            selectedGame.InstalledDlssNrOnAmdMode = null;

            RefreshGameLists();

            _persistenceService.SaveGames(_allGames);
            GameAnalyzerService.FlushCacheToDisk();

            return true;
        }

        private async Task<bool> ConfirmQuickInstallAntiCheatAsync(Game selectedGame)
        {
            // Same risk confirmation as Manage - Quick Install used to skip the anti-cheat warning entirely.
            if (await Task.Run(() => AntiCheatHelper.IsPresent(selectedGame.InstallPath)))
            {
                var antiCheatMsg = string.Format(GetResourceString("TxtAntiCheatConfirmMsg",
                    "{0} uses anti-cheat protection.\n\nInjecting OptiScaler or swapping DLLs can get your account banned in online modes. Only continue if you play offline or the game officially allows it.\n\nInstall anyway?"), selectedGame.Name);
                if (!await new ConfirmDialog(this, GetResourceString("TxtAntiCheatTitle", "Anti-cheat detected"), antiCheatMsg,
                        confirmText: GetResourceString("TxtAntiCheatInstallAnyway", "Install anyway")).ShowDialog<bool>(this))
                    return false;
            }

            return true;
        }

        private async Task<(bool Proceed, bool ModeBBridge)> TryQuickSetupNrDefaultAsync(Game selectedGame)
        {
            // AMD DLSS Neural Rendering ("Setup NR") default — see
            // ManageDefaultVersionsWindow and DlssNrOnAmdService.InstallForQuickPathAsync.
            // Only ever configured when the default GPU is AMD (see that window's own
            // gate), so no separate vendor check is needed here — but ShowExperimentalFeatures
            // is a *different* switch (in this same window's Settings), so turning it off
            // must disable this default's effect immediately, not just hide the UI that
            // configured it — re-checked here rather than trusting the stored value alone.
            bool modeBBridge = false;
            var dlssNrDefaultMode = _componentService.Config.DefaultDlssNrOnAmdMode;
            if (_componentService.Config.ShowExperimentalFeatures &&
                !string.IsNullOrEmpty(dlssNrDefaultMode) && dlssNrDefaultMode != "none" &&
                AmdNrBridgeService.IsModeOffered(dlssNrDefaultMode))
            {
                var dlssNrResult = await AppViewServices.CreateDlssNrService()
                    .InstallForQuickPathAsync(this, selectedGame, dlssNrDefaultMode, _componentService);

                if (dlssNrDefaultMode == "daniel-only")
                {
                    // Standalone mod, not compatible with OptiScaler — mirrors
                    // ManageGameWindow.ExecuteInstallAsync, which returns right after Mode A
                    // succeeds/fails instead of falling through to an OptiScaler install.
                    if (dlssNrResult == DlssNrOnAmdService.QuickPathResult.Failed)
                    {
                        await new ConfirmDialog(
                            this,
                            GetResourceString("TxtError", "Error"),
                            GetResourceString("TxtSetupNrDanielInstallFailed", "Failed to install danielblnc's mod."),
                            isAlert: true
                        ).ShowDialog<bool>(this);
                    }
                    else if (dlssNrResult == DlssNrOnAmdService.QuickPathResult.Success)
                    {
                        if (!_platform.IsWindows())
                            await LinuxNrInstallHelper.ApplyLaunchOptionsAsync(this, selectedGame);
                        RefreshGameLists();
                        _persistenceService.SaveGames(_allGames);
                        ShowToast(GetResourceString("TxtSetupNrDanielInstalledDone", "danielblnc's mod installed successfully."));
                        await HideToastAfterAsync(1500);
                    }
                    return (false, modeBBridge);
                }

                if (dlssNrResult == DlssNrOnAmdService.QuickPathResult.Success && dlssNrDefaultMode == "daniel-and-opti")
                    modeBBridge = true;
            }

            // Linux: a game that already had the mod gets OptiScaler next to it the same way.
            if (!_platform.IsWindows() && selectedGame.IsDlssNrOnAmdInstalled)
                modeBBridge = true;

            return (true, modeBBridge);
        }

        private async Task<string?> ResolveQuickInstallVersionAsync()
        {
            // Determine version to install: use configured default, fall back to latest per channel
            string versionToInstall;

            var configuredDefault = _componentService.EffectiveDefaultOptiScalerVersion;
            if (!string.IsNullOrEmpty(configuredDefault))
            {
                versionToInstall = configuredDefault;
            }
            else
            {
                versionToInstall = _componentService.LatestStableVersion ?? "";
            }

            if (string.IsNullOrEmpty(versionToInstall))
            {
                await new ConfirmDialog(
                    this,
                    GetResourceString("TxtNoVersions", "No Versions Available"),
                    GetResourceString("TxtNoVersionsFound", "No OptiScaler versions are available for installation."),
                    isAlert: true
                ).ShowDialog<bool>(this);
                return null;
            }

            if (ComponentManagementService.IsOptiScalerDownloadActive(versionToInstall))
            {
                var inProgressFmtMain = GetResourceString("TxtDownloadInProgressFormat", "A download is already in progress for v{0}.");
                ShowSecondaryToast(string.Format(inProgressFmtMain, versionToInstall));
                return null;
            }

            return versionToInstall;
        }

        private async Task<bool> DownloadQuickInstallOptiScalerAsync(string versionToInstall)
        {
            // Get cache paths
            var optiCacheDir = _componentService.GetOptiScalerCachePath(versionToInstall);

            // Download OptiScaler if not in cache
            if (!Directory.Exists(optiCacheDir) || Directory.GetFiles(optiCacheDir, "*.*", SearchOption.AllDirectories).Length == 0)
            {
                ShowToast(string.Format(GetResourceString("TxtInstallingFormat", "Downloading OptiScaler v{0}... {1}%"), versionToInstall, 0), showProgress: true, progressPercent: 0);

                try
                {
                    var progress = new Progress<double>(p =>
                    {
                        UpdateToastProgress(string.Format(GetResourceString("TxtInstallingFormat", "Downloading OptiScaler v{0}... {1}%"), versionToInstall, (int)p), p);
                    });

                    await _componentService.DownloadOptiScalerAsync(versionToInstall, progress);
                    ShowToast(string.Format(GetResourceString("TxtExtractingFormat", "Extracting and installing v{0}..."), versionToInstall), showProgress: true, progressPercent: null);
                }
                catch (Exception downloadEx)
                {
                    if (downloadEx is VersionUnavailableException vex &&
                        vex.Message.Contains("Download already in progress", StringComparison.OrdinalIgnoreCase))
                    {
                        var inProgressFmtVex = GetResourceString("TxtDownloadInProgressFormat", "A download is already in progress for v{0}.");
                        ShowSecondaryToast(string.Format(inProgressFmtVex, vex.Version));
                        return false;
                    }

                    HideToast();

                    // Show error dialog
                    await new ConfirmDialog(
                        this,
                        GetResourceString("TxtError", "Error"),
                        string.Format(
                            GetResourceString("TxtDownloadOptiScalerErrorFormat", "Failed to download OptiScaler {0}: {1}"),
                            versionToInstall, UserErrorFormatter.Describe(downloadEx)),
                        isAlert: true
                    ).ShowDialog<bool>(this);
                    return false;
                }
            }

            return true;
        }

        private async Task<QuickInstallResult?> PrepareAndInstallOptiScalerAsync(Game selectedGame, string versionToInstall, bool modeBBridge)
        {
            var installService = AppServices.Installations;
            var optiCacheDir = _componentService.GetOptiScalerCachePath(versionToInstall);

            ReseedQuickInstallFrameGeneration(selectedGame);

            // Streamline is no longer tied to "is this a Nightly version" — it's tied
            // to whether the game's (Auto-resolved) FG configuration actually needs it.
            // isNightlyChannel is kept separately only for the Fakenvapi-bundling quirk
            // of Nightly packages.
            var isNightlyChannel = _componentService.IsNightlyOptiScalerVersion(versionToInstall);
            var fgConfigService = AppServices.FrameGeneration;
            var quickInstallGpu = GpuSelectionHelper.GetPreferredGpu(_gpuService, _componentService.Config.DefaultGpuId);
            var installStreamline = selectedGame.FrameGenerationSettings != null &&
                fgConfigService.RequiresStreamline(selectedGame.FrameGenerationSettings, fgConfigService.DetectCapabilities(selectedGame, quickInstallGpu), versionToInstall);
            var mfgWithEnabler = selectedGame.FrameGenerationSettings?.Output == FrameGenerationOutput.DlssG &&
                selectedGame.FrameGenerationSettings?.NvngxReplacement is FrameGenerationNvngxReplacement.Arturs or FrameGenerationNvngxReplacement.Combo;
            var streamlineCacheDir = string.Empty;
            if (installStreamline)
            {
                try
                {
                    var streamlineVersion = selectedGame.FrameGenerationSettings?.StreamlineVersion;
                    if (string.IsNullOrEmpty(streamlineVersion))
                        streamlineVersion = _componentService.LatestStreamlineVersion;
                    ShowToast(string.Format(GetResourceString("TxtExtractingFormat", "Extracting and installing v{0}..."), "Streamline"), showProgress: true, progressPercent: null);
                    streamlineCacheDir = await _componentService.DownloadStreamlineAsync(streamlineVersion ?? "");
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

            // ── Determine Fakenvapi / NukemFG install based on configured defaults
            // For OptiScaler >= 0.9, these components are bundled; skip them
            bool versionIncludesBundled = false;
            {
                var vMatch = System.Text.RegularExpressions.Regex.Match(versionToInstall, @"^v?(\d+(?:\.\d+)*)");
                if (vMatch.Success && Version.TryParse(vMatch.Groups[1].Value, out var parsedVer))
                    versionIncludesBundled = parsedVer.Major > 0 || parsedVer.Minor >= 9;
            }

            var configuredFakenvapi = versionIncludesBundled ? null : _componentService.Config.DefaultFakenvapiVersion;
            // Resolve on demand: the startup release fetch can be skipped by the
            // 15-minute cooldown or lost to GitHub's rate limit, and the raw property is
            // then null — which used to silently turn this component's install off.
            if (configuredFakenvapi == ComponentManagementService.LatestAvailableTag)
                configuredFakenvapi = await _componentService.ResolveLatestFakenvapiVersionAsync();
            bool installFakenvapi = !string.IsNullOrEmpty(configuredFakenvapi) &&
                                    !configuredFakenvapi.Equals("none", StringComparison.OrdinalIgnoreCase);

            var configuredNukemFG = versionIncludesBundled ? null : _componentService.Config.DefaultNukemFGVersion;
            if (configuredNukemFG == ComponentManagementService.LatestAvailableTag)
                configuredNukemFG = _componentService.GetDownloadedNukemFGVersions().FirstOrDefault();
            bool installNukemFG = !string.IsNullOrEmpty(configuredNukemFG) &&
                                  !configuredNukemFG.Equals("none", StringComparison.OrdinalIgnoreCase);

            var fakeCacheDir = installFakenvapi
                ? _componentService.GetFakenvapiCachePath(configuredFakenvapi!)
                : _componentService.GetFakenvapiCachePath();
            var nukemCacheDir = installNukemFG
                ? _componentService.GetNukemFGCachePath(configuredNukemFG!)
                : _componentService.GetNukemFGCachePath();

            // Nightly does not bundle Fakenvapi. Preserve a game's existing copy,
            // otherwise use the latest official Fakenvapi release automatically.
            var quickInstallDir = installService.DetermineInstallDirectory(selectedGame);
            var nightlyFakenvapiMissing = isNightlyChannel &&
                (string.IsNullOrWhiteSpace(quickInstallDir) ||
                 !File.Exists(System.IO.Path.Combine(quickInstallDir, "fakenvapi.dll")));
            if (nightlyFakenvapiMissing)
            {
                try
                {
                    fakeCacheDir = await _componentService.DownloadLatestFakenvapiAsync();
                    installFakenvapi = true;
                }
                catch (Exception ex)
                {
                    HideToast();
                    await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                        UserErrorFormatter.Describe(ex), isAlert: true)
                        .ShowDialog<bool>(this);
                    return null;
                }
            }
            else if (!isNightlyChannel && installFakenvapi && !_componentService.IsFakenvapiCached(configuredFakenvapi!))
            {
                try
                {
                    ShowToast(string.Format(
                        GetResourceString("TxtDownloadingFakenvapiFormat", "Downloading Fakenvapi v{0}..."),
                        configuredFakenvapi), showProgress: true, progressPercent: 0);
                    var fakeProgress = new Progress<double>(p =>
                        UpdateToastProgress(string.Format(
                            GetResourceString("TxtDownloadingFakenvapiPercentFormat", "Downloading Fakenvapi v{0}... {1}%"),
                            configuredFakenvapi, (int)p), p));
                    fakeCacheDir = await _componentService.DownloadFakenvapiAsync(configuredFakenvapi!, fakeProgress);
                }
                catch (Exception ex)
                {
                    HideToast();
                    await new ConfirmDialog(this, GetResourceString("TxtWarning", "Warning"),
                        string.Format(
                            GetResourceString("TxtDownloadFakenvapiErrorFormat", "Failed to download Fakenvapi v{0}: {1}"),
                            configuredFakenvapi ?? "", UserErrorFormatter.Describe(ex)), isAlert: true)
                        .ShowDialog<bool>(this);
                    installFakenvapi = false;
                }
            }

            // Resolve the configured default profile (null = built-in default → no .ini written)
            var profileService = AppServices.Profiles;
            var defaultProfileName = _componentService.Config.DefaultProfileName ?? OptiScalerProfile.BuiltInDefaultName;
            OptiScalerProfile? defaultProfile = null;
            if (!string.Equals(defaultProfileName, OptiScalerProfile.BuiltInDefaultName, StringComparison.OrdinalIgnoreCase))
                defaultProfile = profileService.GetProfileByName(defaultProfileName);

            // Resolve the configured default injection DLL ("Auto" / unset → dxgi.dll,
            // matching ManageGameWindow's own fallback when no compatibility-list hint exists).
            var injectionMethod = _componentService.Config.DefaultInjectionMethod;
            if (string.IsNullOrEmpty(injectionMethod) || injectionMethod.Equals("auto", StringComparison.OrdinalIgnoreCase))
                injectionMethod = "dxgi.dll";

            // "Mod + OptiScaler" always answers danielblnc's own proxy-DLL prompt with
            // "dbghelp" (see DlssNrOnAmdService.DriveInstallerAsync) — force dxgi.dll for
            // OptiScaler's own slot regardless of any other configured default so the two
            // never collide.
            if (modeBBridge)
                injectionMethod = "dxgi.dll";

            // Install with default settings (backup always enabled)
            var preferredGpuForFsr4 = GpuSelectionHelper.GetPreferredGpu(_gpuService, _componentService.Config.DefaultGpuId);
            var isRdna4 = GpuSelectionHelper.IsRdna4(preferredGpuForFsr4);
            var isRdna2 = GpuSelectionHelper.IsRdna2(preferredGpuForFsr4);

            var quickInstallDlssEnablerCacheDir = await ResolveDlssEnablerCacheForQuickInstallAsync(selectedGame, mfgWithEnabler);
            if (quickInstallDlssEnablerCacheDir == null) return null;

            // Re-show a distinct status here: if the DLSS Enabler Mirror download above
            // ran, the toast is otherwise left frozen at "Downloading... 100%" for the
            // whole file-copy/hash install step below, which looks stuck.
            ShowToast(string.Format(GetResourceString("TxtExtractingFormat", "Extracting and installing v{0}..."), versionToInstall), showProgress: true, progressPercent: null);

            var resolvedGameDir = await installService.InstallOptiScalerAsync(
                selectedGame,
                optiCacheDir,
                injectionMethod,
                installFakenvapi: installFakenvapi,
                fakenvapiCachePath: fakeCacheDir,
                installNukemFG: installNukemFG,
                nukemFGCachePath: nukemCacheDir,
                optiscalerVersion: versionToInstall,
                profile: defaultProfile,
                isRdna4: isRdna4, isRdna2: isRdna2,
                installStreamline: installStreamline,
                streamlineCachePath: streamlineCacheDir,
                ensureFakenvapiIfMissing: isNightlyChannel,
                installDlssEnabler: mfgWithEnabler,
                dlssEnablerCachePath: quickInstallDlssEnablerCacheDir,
                gpu: preferredGpuForFsr4,
                dxgiSpoofing: _componentService.Config.DefaultDxgiSpoofing ?? "auto"
            );

            return new QuickInstallResult
            {
                GameDir = resolvedGameDir,
                PreferredGpu = preferredGpuForFsr4,
                IsRdna4 = isRdna4,
                IsRdna2 = isRdna2,
                InjectionMethod = injectionMethod,
                FakenvapiVersion = installFakenvapi ? configuredFakenvapi : null,
                NukemFGVersion = installNukemFG ? configuredNukemFG : null,
            };
        }










    }
}
