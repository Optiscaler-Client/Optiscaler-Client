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
        private async Task ScheduleStartupUpdatesAsync(CancellationToken cancellationToken)
        {
            // Compatibility information is independent from component-version checks. Already
            // started in MainWindow_Loaded (so Manage Game can show a short loading state instead
            // of a misleading "not found" result while a new cache is being built, and so the
            // first-run scan path can await the same task) - just await it here too.
            var compatibilityRefreshTask = _compatibilityRefreshTask ??= RefreshCompatibilityListOnStartupAsync();
            // RenoDX (experimental, opt-in) shares the same startup-refresh shape — independent of
            // component-version checks, never blocks startup. Only meaningfully used once the
            // switch is on, but refreshing it unconditionally keeps the cache warm for whenever the
            // user does turn it on, same low cost as the compatibility list's own refresh.
            var renodxModsRefreshTask = RefreshRenodxModsOnStartupAsync();
            // Same reasoning for "Setup NR" — danielblnc's mod list (GetReleasesAsync) is cached
            // statically in DlssNrOnAmdService, so warming it here means CmbDlssNrDanielVersion in
            // Manage Game (only shown once experimental features + a Setup NR mode are picked) has
            // its versions ready immediately instead of the user watching a multi-second GitHub
            // fetch the very first time they select the mod.
            var dlssNrOnAmdRefreshTask = RefreshDlssNrOnAmdOnStartupAsync();
            bool versionsEmpty = _componentService.OptiScalerAvailableVersions.Count == 0;

            if (versionsEmpty)
            {
                // No cached data — show loading overlay immediately and skip the idle delay
                if (_overlayLoading != null) _overlayLoading.IsVisible = true;
            }

            try
            {
                if (!versionsEmpty)
                {
                    await Task.Delay(TimeSpan.FromSeconds(8), cancellationToken);
                    if (cancellationToken.IsCancellationRequested) return;
                }

                await CheckUpdatesOnStartupAsync(cancellationToken);
                await compatibilityRefreshTask;
                await renodxModsRefreshTask;
                await dlssNrOnAmdRefreshTask;
            }
            catch (OperationCanceledException)
            {
            }
            catch (GitHubRateLimitException)
            {
                await ShowGitHubRateLimitDialogAsync();
            }
            catch
            {
            }
            finally
            {
                if (_overlayLoading != null) _overlayLoading.IsVisible = false;
            }
        }

        private async Task CheckUpdatesOnStartupAsync(CancellationToken cancellationToken)
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                await _componentService.CheckForUpdatesAsync();

                // Best-effort, never blocks startup or surfaces an error - see CheckAppUpdateNotificationAsync.
                try { await CheckAppUpdateNotificationAsync(); }
                catch (Exception ex) { DebugWindow.Log($"[MainWindow] App update notification check failed: {ex.Message}"); }
            }
            catch (OperationCanceledException) { }
            catch (GitHubRateLimitException)
            {
                throw; // bubble up to ScheduleStartupUpdatesAsync
            }
            catch (Exception ex) { DebugWindow.Log($"[MainWindow] CheckForUpdatesAsync failed: {ex.Message}"); }
            finally
            {
                ComponentStatusChanged();
            }
        }

        private async Task RefreshCompatibilityListOnStartupAsync()
        {
            try { await _viewServices.CompatibilityList.CheckForUpdatesAsync(); }
            catch (Exception ex) { DebugWindow.Log($"[MainWindow] CompatibilityListService refresh failed: {ex.Message}"); }
        }

        private void CompatibilityListService_RefreshStarted(object? sender, EventArgs e)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_windowLifetimeCts.IsCancellationRequested) return;
                ShowToast(GetResourceString("TxtFetchingResourcesToast", "Fetching resources…"), showProgress: true, progressPercent: null);
            });
        }

        private void CompatibilityListService_RefreshCompleted(object? sender, EventArgs e)
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (_windowLifetimeCts.IsCancellationRequested) return;
                SafeFireAndForget.Run(() => HideToastAfterAsync(1200), context: nameof(CompatibilityListService_RefreshCompleted));
            });
        }

        private async Task RefreshRenodxModsOnStartupAsync()
        {
            try { await _viewServices.RenodxMods.CheckForUpdatesAsync(); }
            catch (Exception ex) { DebugWindow.Log($"[MainWindow] RenodxModsService refresh failed: {ex.Message}"); }
        }

        private async Task RefreshDlssNrOnAmdOnStartupAsync()
        {
            try { await _viewServices.CreateDlssNrService().GetReleasesAsync(); }
            catch (Exception ex) { DebugWindow.Log($"[MainWindow] DlssNrOnAmdService refresh failed: {ex.Message}"); }
            try { await _viewServices.AmdNrBridge.GetReleasesAsync(); }
            catch (Exception ex) { DebugWindow.Log($"[MainWindow] AmdNrBridgeService refresh failed: {ex.Message}"); }
        }

        /// <summary>
        /// Shows the "Update Available" popup once per newly-released app version. Runs on every
        /// startup, but stays silent unless the latest GitHub release is newer than the version
        /// currently running (so it never re-appears just because the user already updated) and
        /// hasn't already been shown and dismissed for that specific version.
        /// </summary>
        private async Task CheckAppUpdateNotificationAsync()
        {
            var appUpdateService = _viewServices.CreateAppUpdateService();
            bool hasUpdate = await appUpdateService.CheckForAppUpdateAsync();
            if (!hasUpdate || string.IsNullOrEmpty(appUpdateService.LatestVersion))
                return;

            var latest = appUpdateService.LatestVersion;
            var config = _componentService.Config;

            bool alreadyNotified = config.LastNotifiedUpdateVersion == latest && config.UpdateNotificationDismissed;
            if (alreadyNotified)
                return;

            var popup = new UpdateAvailableWindow(this, latest);
            await popup.ShowDialog(this);

            config.LastNotifiedUpdateVersion = latest;
            config.UpdateNotificationDismissed = true;
            _componentService.SaveConfiguration();
        }

        private async Task ShowGitHubRateLimitDialogAsync()
        {
            await new ConfirmDialog(
                this,
                GetResourceString("TxtGitHubRateLimitTitle", "GitHub Rate Limit Reached"),
                GetResourceString("TxtGitHubRateLimitMsg",
                    "Could not fetch version data from GitHub (HTTP 403 — too many requests).\n\nPlease wait a few minutes and restart the application.\n\nIn the meantime, you can still install any OptiScaler versions already cached locally."),
                isAlert: true,
                iconOverride: "\uF4A4"
            ).ShowDialog<object>(this);
        }
    }
}
