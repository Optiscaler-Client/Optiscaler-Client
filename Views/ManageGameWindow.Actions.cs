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
        private void BtnEditImage_Click(object sender, RoutedEventArgs e)
        {
            ShowCoverModal();
        }

        private void ShowCoverModal()
        {
            var bdCoverModal = this.FindControl<Grid>("BdCoverModal");
            var imgPreview = this.FindControl<Image>("ImgCoverPreview");
            var txtCoverPath = this.FindControl<TextBlock>("TxtCoverPath");

            _pendingCoverPath = null;
            if (imgPreview != null)
            {
                imgPreview.Source = null;
                TrySetCoverImage(imgPreview, _game.CoverImageUrl);
            }
            var noImage = GetResourceString("TxtNoImageSelected", "No image selected");
            if (txtCoverPath != null) txtCoverPath.Text = string.IsNullOrWhiteSpace(_game.CoverImageUrl) ? noImage : _game.CoverImageUrl;

            if (bdCoverModal != null) bdCoverModal.IsVisible = true;
        }

        private void HideCoverModal()
        {
            var bdCoverModal = this.FindControl<Grid>("BdCoverModal");
            if (bdCoverModal != null) bdCoverModal.IsVisible = false;
        }

        private async void BtnCoverSelect_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var files = await this.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions()
                    {
                        Title = "Select Game Cover Image",
                        AllowMultiple = false,
                        FileTypeFilter = new List<FilePickerFileType>
                        {
                            new FilePickerFileType("Image Files")
                            {
                                Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp" }
                            }
                        }
                    });

                    if (files == null || files.Count == 0) return;

                    var path = files[0].Path.LocalPath;
                    if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return;

                    _pendingCoverPath = path;

                    var imgPreview = this.FindControl<Image>("ImgCoverPreview");
                    if (imgPreview != null) imgPreview.Source = new Bitmap(path);

                    var txtCoverPath = this.FindControl<TextBlock>("TxtCoverPath");
                    if (txtCoverPath != null) txtCoverPath.Text = path;
                }
                catch (Exception ex)
                {
                    SafeFireAndForget.Run(() => new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                        UserErrorFormatter.Format(GetResourceString("TxtImageLoadErrorFormat", "Could not load image:\n{0}"), ex))
                        .ShowDialog<object>(this), context: nameof(BtnCoverSelect_Click));
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnCoverSelect_Click));
            }
        }

        private void BtnCoverApply_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_pendingCoverPath) || !File.Exists(_pendingCoverPath))
            {
                HideCoverModal();
                return;
            }

            _game.CoverImageUrl = _pendingCoverPath;
            var imgGameCover = this.FindControl<Image>("ImgGameCover");
            if (imgGameCover != null) imgGameCover.Source = new Bitmap(_pendingCoverPath);

            HideCoverModal();
        }

        private void BtnCoverCancel_Click(object sender, RoutedEventArgs e)
        {
            HideCoverModal();
        }

        private async void BtnCoverReset_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _pendingCoverPath = null;
                _game.CoverImageUrl = null;

                string appIdKey = !string.IsNullOrWhiteSpace(_game.AppId) ? _game.AppId : _game.Name;
                try
                {
                    using var metadataService = _viewServices.CreateMetadataService();
                    metadataService.DeleteSentinel(appIdKey);
                    metadataService.DeleteCoverCache(appIdKey);
                    if (!string.IsNullOrEmpty(_game.Name) && !string.Equals(_game.Name, appIdKey, StringComparison.OrdinalIgnoreCase))
                    {
                        metadataService.DeleteCoverCache(_game.Name);
                    }

                    string? folderName = !string.IsNullOrWhiteSpace(_game.InstallPath)
                        ? System.IO.Path.GetFileName(_game.InstallPath.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar))
                        : null;
                    var defaultCover = await metadataService.FetchAndCacheCoverImageAsync(_game.Name, appIdKey, fallbackName: folderName, game: _game);
                    _game.CoverImageUrl = defaultCover;
                }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[ManageGame] Cover reset fetch failed: {ex.Message}");
                    _game.CoverImageUrl = null;
                }

                var imgGameCover = this.FindControl<Image>("ImgGameCover");
                if (imgGameCover != null)
                {
                    imgGameCover.Source = null;
                    TrySetCoverImage(imgGameCover, _game.CoverImageUrl);
                }

                var imgPreview = this.FindControl<Image>("ImgCoverPreview");
                if (imgPreview != null)
                {
                    imgPreview.Source = null;
                    TrySetCoverImage(imgPreview, _game.CoverImageUrl);
                }

                var txtCoverPath = this.FindControl<TextBlock>("TxtCoverPath");
                var noImage2 = GetResourceString("TxtNoImageSelected", "No image selected");
                if (txtCoverPath != null) txtCoverPath.Text = string.IsNullOrWhiteSpace(_game.CoverImageUrl) ? noImage2 : _game.CoverImageUrl;

                HideCoverModal();
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnCoverReset_Click));
            }
        }

        private async void BtnCoverDelete_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                _pendingCoverPath = null;

                string appIdKey = !string.IsNullOrWhiteSpace(_game.AppId) ? _game.AppId : _game.Name;
                using var metadataService = _viewServices.CreateMetadataService();
                try
                {
                    metadataService.DeleteCoverCache(appIdKey);

                    var coversCachePath = System.IO.Path.Combine(AppPaths.GetAppDataRoot(), "Covers");
                    if (!string.IsNullOrEmpty(_game.CoverImageUrl) && File.Exists(_game.CoverImageUrl))
                    {
                        var fullPath = System.IO.Path.GetFullPath(_game.CoverImageUrl);
                        var cacheDir = System.IO.Path.GetFullPath(coversCachePath);
                        if (fullPath.StartsWith(cacheDir, StringComparison.OrdinalIgnoreCase))
                        {
                            File.Delete(fullPath);
                        }
                    }
                }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[ManageGame] Cover delete failed: {ex.Message}");
                }

                // Fall back to the exe-icon cover (regenerated, since the cache wipe removed it) rather than
                // the generic placeholder; it stays replaceable by a real cover on the next fetch.
                try { _game.CoverImageUrl = await metadataService.GetOrCreateIconCoverAsync(_game, appIdKey); }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[ManageGame] Icon cover after delete failed: {ex.Message}");
                    _game.CoverImageUrl = null;
                }

                var imgGameCover = this.FindControl<Image>("ImgGameCover");
                if (imgGameCover != null)
                {
                    imgGameCover.Source = null;
                    TrySetCoverImage(imgGameCover, _game.CoverImageUrl);
                }

                var imgPreview = this.FindControl<Image>("ImgCoverPreview");
                if (imgPreview != null)
                {
                    imgPreview.Source = null;
                    TrySetCoverImage(imgPreview, _game.CoverImageUrl);
                }

                var txtCoverPath = this.FindControl<TextBlock>("TxtCoverPath");
                var noImage = GetResourceString("TxtNoImageSelected", "No image selected");
                if (txtCoverPath != null) txtCoverPath.Text = noImage;

                HideCoverModal();
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnCoverDelete_Click));
            }
        }

        private void BtnEditTitle_Click(object sender, RoutedEventArgs e)
        {
            var txtGameName = this.FindControl<TextBlock>("TxtGameName");
            var txtGameNameEdit = this.FindControl<TextBox>("TxtGameNameEdit");
            if (txtGameName == null || txtGameNameEdit == null) return;

            if (!txtGameNameEdit.IsVisible)
            {
                txtGameNameEdit.Text = _game.Name;
                txtGameNameEdit.IsVisible = true;
                txtGameName.IsVisible = false;
                txtGameNameEdit.Focus();
                txtGameNameEdit.SelectAll();
                txtGameNameEdit.KeyDown -= TxtGameNameEdit_KeyDown;
                txtGameNameEdit.KeyDown += TxtGameNameEdit_KeyDown;
                txtGameNameEdit.LostFocus -= TxtGameNameEdit_LostFocus;
                txtGameNameEdit.LostFocus += TxtGameNameEdit_LostFocus;
            }
            else
            {
                CommitTitleEdit();
            }
        }

        private void TxtGameNameEdit_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                CommitTitleEdit();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                CancelTitleEdit();
                e.Handled = true;
            }
        }

        private void TxtGameNameEdit_LostFocus(object? sender, RoutedEventArgs e)
        {
            CommitTitleEdit();
        }

        private void CommitTitleEdit()
        {
            var txtGameName = this.FindControl<TextBlock>("TxtGameName");
            var txtGameNameEdit = this.FindControl<TextBox>("TxtGameNameEdit");
            if (txtGameName == null || txtGameNameEdit == null) return;

            var newName = txtGameNameEdit.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(newName))
                if (!string.IsNullOrWhiteSpace(newName) && !string.Equals(newName, _game.Name, StringComparison.Ordinal))
                {
                    _game.Name = newName;
                    txtGameName.Text = newName;
                    ToolTip.SetTip(txtGameName, newName);

                    // If game title changed, delete any sentinel so next refresh/scan re-evaluates cover fetching with the new name
                    string appIdKey = !string.IsNullOrWhiteSpace(_game.AppId) ? _game.AppId : _game.Name;
                    try
                    {
                        using var metadataService = _viewServices.CreateMetadataService();
                        metadataService.DeleteSentinel(appIdKey);
                        metadataService.DeleteSentinel(newName);
                    }
                    catch { }
                }

            txtGameNameEdit.IsVisible = false;
            txtGameName.IsVisible = true;
        }

        private void CancelTitleEdit()
        {
            var txtGameName = this.FindControl<TextBlock>("TxtGameName");
            var txtGameNameEdit = this.FindControl<TextBox>("TxtGameNameEdit");
            if (txtGameName == null || txtGameNameEdit == null) return;

            txtGameNameEdit.IsVisible = false;
            txtGameName.IsVisible = true;
        }

        private bool _isAnimatingClose = false;

        private void BtnClose_Click(object sender, RoutedEventArgs e) => SafeFireAndForget.Run(() => CloseAnimated(), context: nameof(BtnClose_Click));

        private void BtnHelp_Click(object? sender, RoutedEventArgs e)
        {
            Close();
            if (_ownerWindow is MainWindow mainWindow)
                mainWindow.NavigateToHelp("game-management");
        }

        private async Task CloseAnimated()
        {
            if (_isAnimatingClose) return;
            _isAnimatingClose = true;
            DialogDimHelper.HideDimNow(this);
            var rootPanel = this.FindControl<Panel>("RootPanel");
            if (rootPanel != null) rootPanel.Opacity = 0;
            await Task.Delay(220);
            this.Close();
        }

        private void BtnOpenFolder_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string? dirToOpen = null;
                var installService = AppServices.Installations;
                var determinedDir = installService.DetermineInstallDirectory(_game);

                if (!string.IsNullOrEmpty(determinedDir) && Directory.Exists(determinedDir))
                    dirToOpen = determinedDir;
                else if (!string.IsNullOrEmpty(_game.InstallPath) && Directory.Exists(_game.InstallPath))
                    dirToOpen = _game.InstallPath;
                else if (!string.IsNullOrEmpty(_game.ExecutablePath))
                    dirToOpen = System.IO.Path.GetDirectoryName(_game.ExecutablePath);

                if (string.IsNullOrEmpty(dirToOpen) || !Directory.Exists(dirToOpen))
                {
                    SafeFireAndForget.Run(() => new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                        GetResourceString("TxtInstallDirNotFound", "The installation directory could not be found.")).ShowDialog<object>(this), context: nameof(BtnOpenFolder_Click));
                    return;
                }

                PlatformServiceFactory.CreateShellService().OpenFolder(dirToOpen);
            }
            catch (Exception ex)
            {
                SafeFireAndForget.Run(() => new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                    UserErrorFormatter.Format(GetResourceString("TxtOpenFolderErrorFormat", "Could not open folder:\n{0}"), ex))
                    .ShowDialog<object>(this), context: nameof(BtnOpenFolder_Click));
            }
        }

        private async void BtnInstall_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                try { await ExecuteInstallAsync(false); }
                catch (Exception ex) { DebugWindow.Log($"[ManageGame] Install failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnInstall_Click));
            }
        }

        private async void BtnInstallManual_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                try { await ExecuteInstallAsync(true); }
                catch (Exception ex) { DebugWindow.Log($"[ManageGame] Manual install failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnInstallManual_Click));
            }
        }

        /// <summary>Same folder-resolution OptiScaler's own install uses (GameInstallationService.
        /// DetermineInstallDirectory — handles Unreal's Binaries/Win64 and Phoenix layouts, not just
        /// InstallPath's root) — kept in sync so "is the mod's exe staged here" checks (see
        /// IsDanielModStagedButIncomplete) look in the same place the wizard actually staged it.</summary>
        private string? ResolveDanielModGameDir() => AppServices.Installations.DetermineInstallDirectory(_game);

        /// <summary>Downloads (if not already cached) and stages danielblnc's installer into the game
        /// folder, showing progress on the same bar used for OptiScaler downloads — done here, before
        /// the wizard modal opens, so the modal itself no longer needs its own download step. Returns
        /// the game folder on success, or null (after showing an error) on failure.</summary>
        /// <summary>Offers to add a Windows Defender exclusion for the game folder and the mod's
        /// cache folder before danielblnc's installer ever lands there — that installer is small and
        /// unsigned, so Defender sometimes flags it when the user later runs it manually themselves
        /// (an action this app has no visibility into, so there's no failure to react to at that
        /// point — see WindowsDefenderExclusionHelper). Skips the prompt entirely once
        /// Game.DlssNrDefenderExclusionAdded is already true. There is deliberately no unprivileged
        /// "is it already excluded?" probe here anymore — Get-MpPreference now refuses to report
        /// ExclusionPath to a non-admin process on current Windows builds (it returns an "N/A: Must be
        /// an administrator..." string with exit code 0 instead of throwing, which used to get
        /// misread as a literal excluded path and never matched anything — silently useless, so it
        /// always re-prompted for an exclusion the user had actually already added by hand). The
        /// user's own word (via the dialog's "Continue" button) is the only reliable signal available
        /// without elevating just to check. Returns false if the user cancelled outright — the caller
        /// must not proceed to download/stage the installer in that case.</summary>
        private async Task<bool> OfferDanielModDefenderExclusionAsync(string gameDir)
        {
            if (!_platform.IsWindows()) return true;
            if (_game.DlssNrDefenderExclusionAdded) return true;

            var dialog = new ConfirmDialog(this,
                GetResourceString("TxtSetupNrDefenderExclusionOfferTitle", "Windows Defender exclusion"),
                GetResourceString("TxtSetupNrDefenderExclusionOfferMsg",
                    "danielblnc's installer is unsigned, so Defender may flag it. If you trust it, click \"Add exclusion\" (needs admin permission). Otherwise, add the exclusion yourself and press \"Continue\"."),
                confirmText: GetResourceString("TxtSetupNrAddExclusionOnlyBtn", "Add exclusion"),
                thirdButtonText: GetResourceString("TxtSetupNrDefenderExclusionContinueBtn", "Continue")
            );
            var addException = await dialog.ShowDialog<bool>(this);

            if (dialog.ThirdButtonClicked)
            {
                // The user says they've already handled it (manually, or it was excluded before) —
                // take their word for it and stop asking for this game. Left unverified: if a later
                // install fails, CancelStagedDanielModInstallAsync resets this so we ask again instead
                // of trusting an unconfirmed claim forever.
                _game.DlssNrDefenderExclusionAdded = true;
                _game.DlssNrDefenderExclusionVerified = false;
                return true;
            }

            if (addException)
            {
#pragma warning disable CA1416 // Reached only when IPlatformCapabilities reports Windows.
                _game.DlssNrDefenderExclusionAdded = await WindowsDefenderExclusionHelper.TryAddExclusionsAsync(
                    System.IO.Path.Combine(gameDir, Services.DlssNrOnAmdService.StagedExeFileName), _dlssNrService.CacheRootPath);
#pragma warning restore CA1416
                _game.DlssNrDefenderExclusionVerified = _game.DlssNrDefenderExclusionAdded;
                return true;
            }

            return false; // Cancel (or the titlebar X) — don't proceed with the install.
        }

        private async Task<string?> DownloadAndStageDanielModAsync(string version)
        {
            var gameDir = ResolveDanielModGameDir();
            if (gameDir == null)
            {
                await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                    GetResourceString("TxtSetupNrCannotResolveDir", "Could not resolve the game folder.")).ShowDialog<object>(this);
                return null;
            }

            // The actual block happens when the user later double-clicks the installer themselves
            // (outside this app's process — see WindowsDefenderExclusionHelper), not during our own
            // download/copy, so catching a failure here would be too late. Ask up front instead,
            // every time, unless it's already excluded — skips the prompt once it's been added once.
            if (!await OfferDanielModDefenderExclusionAsync(gameDir)) return null;

            var bdProgress = this.FindControl<Border>("BdProgress");
            var prgDownload = this.FindControl<ProgressBar>("PrgDownload");
            var txtProgressState = this.FindControl<TextBlock>("TxtProgressState");
            var downloadingFmt = GetResourceString("TxtSetupNrDownloadingFormat", "Downloading {0} v{1}...{2}");

            try
            {
                if (bdProgress != null) bdProgress.IsVisible = true;
                // Auto Install shows this card indeterminate while waiting (see ShowDanielModAutoInstallingStatus).
                if (prgDownload != null) prgDownload.IsIndeterminate = false;
                var progress = new Progress<double>(p => Dispatcher.UIThread.Post(() =>
                {
                    if (prgDownload != null) prgDownload.Value = p;
                    if (txtProgressState != null) txtProgressState.Text = string.Format(downloadingFmt, "danielblnc", version, $" {p:P0}");
                }));

                try
                {
                    await _dlssNrService.DownloadAsync(version, progress);
                    _dlssNrService.Stage(version, gameDir);
                    return gameDir;
                }
                catch (Exception ex) when (DlssNrOnAmdService.IsSmartScreenBlock(ex))
                {
                    // Ask before touching Defender settings — never add the exclusion silently. Only
                    // offered here (reactively, once we actually hit a block) rather than up front on
                    // every install, since most downloads never get flagged in the first place.
                    bool exclusionAdded = false;
                    if (_platform.IsWindows())
                    {
                        var addException = await new ConfirmDialog(this,
                            GetResourceString("TxtSetupNrSmartScreenBlockedTitle", "Windows Defender blocked this file"),
                            string.Format(GetResourceString("TxtSetupNrSmartScreenBlockedOffer",
                                "Windows Defender flagged {0} as a threat and removed it — common for small, unsigned tools like this one. We can add an exclusion for the game folder and retry the download. This needs administrator permission — Windows will ask you to confirm."),
                                DlssNrOnAmdService.StagedExeFileName),
                            confirmText: GetResourceString("TxtSetupNrAddExclusionBtn", "Add exclusion & retry")
                        ).ShowDialog<bool>(this);

                        if (addException)
                        {
#pragma warning disable CA1416 // Reached only when IPlatformCapabilities reports Windows.
                            exclusionAdded = await WindowsDefenderExclusionHelper.TryAddExclusionsAsync(
                                System.IO.Path.Combine(gameDir, Services.DlssNrOnAmdService.StagedExeFileName), _dlssNrService.CacheRootPath);
#pragma warning restore CA1416
                            _game.DlssNrDefenderExclusionAdded = exclusionAdded;
                            _game.DlssNrDefenderExclusionVerified = exclusionAdded;
                        }
                    }

                    if (exclusionAdded)
                    {
                        try
                        {
                            await _dlssNrService.DownloadAsync(version, progress);
                            _dlssNrService.Stage(version, gameDir);
                            return gameDir;
                        }
                        catch (Exception ex2)
                        {
                            await new ConfirmDialog(this, GetResourceString("TxtError", "Error"), string.Format(
                                GetResourceString("TxtSetupNrLaunchError", "Could not launch the installer: {0}"), ex2.Message)).ShowDialog<object>(this);
                            return null;
                        }
                    }

                    // Declined, or the elevated command itself failed/was cancelled — same manual
                    // fallback instructions either way.
                    await new ConfirmDialog(this, GetResourceString("TxtError", "Error"), string.Format(
                        GetResourceString("TxtSetupNrSmartScreenBlocked",
                            "Windows Defender flagged {0} as a threat and removed it — common for small, unsigned tools. Open Windows Security → Virus & threat protection → Protection history to restore it if you trust danielblnc's official GitHub release, then add an exclusion for the game folder and for \"{1}\" so it isn't removed again, and try again."),
                        DlssNrOnAmdService.StagedExeFileName, _dlssNrService.CacheRootPath)).ShowDialog<object>(this);
                    return null;
                }
            }
            catch (Exception ex)
            {
                await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                    string.Format(GetResourceString("TxtSetupNrLaunchError", "Could not launch the installer: {0}"), ex.Message)).ShowDialog<object>(this);
                return null;
            }
            finally
            {
                if (bdProgress != null) bdProgress.IsVisible = false;
            }
        }

        /// <summary>True when danielblnc's installer is sitting in the game folder from a previous
        /// Setup NR run that was interrupted before "I'm done" ever ran (window closed via the X, or
        /// the installer/weights step never finished) — nothing clears PendingDlssNrOnAmdMode or sets
        /// IsDlssNrOnAmdInstalled until DlssNrOnAmdWizardWindow.FinishAsync actually succeeds, so this
        /// state is fully derived from what's already on Game/disk rather than a new flag.</summary>
        private bool IsDanielModStagedButIncomplete(out string? gameDir)
        {
            gameDir = ResolveDanielModGameDir();
            if (gameDir == null || string.IsNullOrEmpty(_game.PendingDlssNrOnAmdMode) || _game.IsDlssNrOnAmdInstalled)
                return false;
            return File.Exists(System.IO.Path.Combine(gameDir, DlssNrOnAmdService.StagedExeFileName));
        }

        /// <summary>Deletes danielblnc's staged installer (and nvngx_dlssnr.dll, if present) and drops
        /// the pending Setup NR selection — called right after either Install path (manual or auto)
        /// detects its own failure (see ExecuteInstallAsync/RunDanielModAutoInstallAsync): staging the
        /// exe never means it's installed, so a run that doesn't finish must leave the game folder
        /// exactly as if Setup NR was never touched. Shows an error dialog if the delete itself fails
        /// (e.g. file in use), unlike the silent CleanupOrphanedDanielModStage below. No-op if
        /// IsDanielModStagedButIncomplete is already false (nothing staged to cancel).
        ///
        /// Also un-trusts a merely-claimed Defender exclusion on failure — but never a verified one
        /// (Game.DlssNrDefenderExclusionVerified): DlssNrDefenderExclusionAdded can be true just because
        /// the user clicked "Continue" on the offer dialog (their word, never actually confirmed — see
        /// OfferDanielModDefenderExclusionAsync), and a failed run is exactly the situation where that
        /// word might have been wrong. A verified exclusion (TryAddExclusions actually succeeded) can't
        /// be the reason install failed the same way, so it's left alone regardless of why this run
        /// failed — otherwise Auto Install would re-ask for an exclusion we already know exists every
        /// time something unrelated (e.g. <paramref name="requiresElevation"/>) goes wrong.</summary>
        /// <param name="requiresElevation">True when the caller knows this failure was
        /// DlssNrOnAmdService.AutomatedInstallResult.RequiresElevation — has nothing to do with
        /// Defender at all, so even an unverified "Continue" claim is left alone rather than re-asked
        /// for no reason.</param>
        private async Task CancelStagedDanielModInstallAsync(bool requiresElevation = false)
        {
            if (!IsDanielModStagedButIncomplete(out var danielGameDir) || danielGameDir == null) return;

            try
            {
                var stagedExe = System.IO.Path.Combine(danielGameDir, DlssNrOnAmdService.StagedExeFileName);
                var stagedNvngx = System.IO.Path.Combine(danielGameDir, "nvngx_dlssnr.dll");
                if (File.Exists(stagedExe)) File.Delete(stagedExe);
                if (File.Exists(stagedNvngx)) File.Delete(stagedNvngx);

                _game.PendingDlssNrOnAmdMode = null;
                _game.PendingDlssNrOnAmdVersion = null;
                if (!requiresElevation && !_game.DlssNrDefenderExclusionVerified)
                    _game.DlssNrDefenderExclusionAdded = false;
                SelectCmbSetupNrTag("none");
                UpdateStatus();
            }
            catch (Exception ex)
            {
                await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                    UserErrorFormatter.Format(GetResourceString("TxtStagedFilesDeleteErrorFormat", "Could not delete the staged files: {0}"), ex))
                    .ShowDialog<object>(this);
            }
        }

        /// <summary>Same cleanup as CancelStagedDanielModInstallAsync, but silent and synchronous — for
        /// UpdateStatus (see below) to self-heal a staged install orphaned by something neither Install
        /// path's own failure handling could see (e.g. the app being killed mid-install), with no
        /// dedicated UI or user confirmation needed for a state the user never intentionally caused.</summary>
        private void CleanupOrphanedDanielModStage()
        {
            if (!IsDanielModStagedButIncomplete(out var danielGameDir) || danielGameDir == null) return;

            try
            {
                var stagedExe = System.IO.Path.Combine(danielGameDir, DlssNrOnAmdService.StagedExeFileName);
                var stagedNvngx = System.IO.Path.Combine(danielGameDir, "nvngx_dlssnr.dll");
                if (File.Exists(stagedExe)) File.Delete(stagedExe);
                if (File.Exists(stagedNvngx)) File.Delete(stagedNvngx);
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[SetupNr] Could not clean up orphaned staged install: {ex.Message}");
            }

            _game.PendingDlssNrOnAmdMode = null;
            _game.PendingDlssNrOnAmdVersion = null;
        }

        /// <summary>"Auto Install" for Setup NR — tries the fully headless/silent install
        /// (DlssNrOnAmdService.RunAutomatedInstallAsync) without ever showing the Setup NR wizard.
        /// Still shows whichever of its two prerequisite dialogs is actually needed: the Defender
        /// exclusion offer (via DownloadAndStageDanielModAsync, unchanged) if it isn't confirmed yet,
        /// and/or the one-time nvngx_dlssnr.dll picker (reusing the wizard's nvngxPickerOnly mode,
        /// since that machine-wide cache has to exist before Stage() can copy it into the game folder)
        /// if it isn't cached yet. On failure, shows the "try Manual Install instead" dialog and
        /// returns false — no fallback attempted here, since Manual Install is now always available as
        /// its own separate button rather than something this method needs to degrade into.</summary>
        private async Task<bool> RunDanielModAutoInstallAsync(bool isModeB)
        {
            var version = _game.PendingDlssNrOnAmdVersion ?? "";

            if (!_dlssNrService.IsNvngxDlssNrCached())
            {
                var picker = new DlssNrOnAmdWizardWindow(this, _game, version, isModeB, nvngxPickerOnly: true);
                await picker.ShowDialog<bool>(this);
                if (!picker.Succeeded) return false;
            }

            // Shown before DownloadAndStageDanielModAsync (not just around RunAutomatedInstallAsync
            // below) because that call already includes its own invisible wait the user could easily
            // read as "did nothing": the Defender exclusion offer's TryAddExclusionsAsync deliberately
            // pauses a couple seconds after adding a fresh exclusion so Defender's real-time protection
            // actually picks it up before the install proceeds (see WindowsDefenderExclusionHelper).
            // The finally block's UpdateStatus() restores whatever the real state actually is
            // afterwards, whether that's success, failure, or the user having cancelled in between.
            ShowDanielModAutoInstallingStatus();
            try
            {
                var gameDir = await DownloadAndStageDanielModAsync(version);
                if (gameDir == null) return false;

                // The download step hid the progress card again; the headless installer is the longest wait.
                ShowDanielModAutoInstallingStatus();

                // v0.3.3+: its own graphical installer opens instead (both Install buttons) — the
                // progress card stays up while the user goes through it. Closing it before it
                // finishes is the user cancelling, so clean up without an error dialog.
                if (DlssNrOnAmdService.HasGuiInstaller(version))
                {
                    if (await _dlssNrService.RunGuiInstallAsync(_game, gameDir, version, isModeB)) return true;
                    await CancelStagedDanielModInstallAsync();
                    return false;
                }

                var result = await _dlssNrService.RunAutomatedInstallAsync(_game, gameDir, version, isModeB);
                if (result == DlssNrOnAmdService.AutomatedInstallResult.Success) return true;

                // Same as the manual path's failure handling: the staged exe never means it's
                // installed, so don't leave it (or nvngx_dlssnr.dll) sitting in the game folder. Needing
                // elevation has nothing to do with Defender, so don't un-trust an exclusion that may
                // well have just been verified this same run (see CancelStagedDanielModInstallAsync).
                bool requiresElevation = result == DlssNrOnAmdService.AutomatedInstallResult.RequiresElevation;
                await CancelStagedDanielModInstallAsync(requiresElevation);

                await new ConfirmDialog(this,
                    GetResourceString("TxtSetupNrAutomationFailedTitle", "Manual install needed"),
                    requiresElevation
                        ? GetResourceString("TxtSetupNrAutomationNeedsAdminMsg", "This game's folder needs administrator rights, so Auto Install can't run the installer silently. Use Manual Install instead — Windows will ask you to confirm.")
                        : GetResourceString("TxtSetupNrAutomationFailedMsg", "We couldn't finish the automated install. Try Manual Install instead."),
                    isAlert: true).ShowDialog<object>(this);
                return false;
            }
            finally
            {
                HideLinuxWrapperInstallingStatus(); // hides the shared progress card, not Linux-specific
                UpdateStatus();
            }
        }

        /// <summary>Linux counterpart to RunDanielModAutoInstallAsync above — danielblnc's own
        /// installer never runs here at all (its HIP-based GPU check can't pass under Wine, see
        /// context/dlssnr-on-amd-linux-setup.md); guentra/DLSS-NR-on-AMD-Linux's unofficial fork is
        /// downloaded, extracted into the game folder and run instead, fully headlessly (guentra's own
        /// --json flag makes its installer never prompt at all, unlike danielblnc's interactive exe —
        /// see DlssNrLinuxWrapperService.RunAutoInstallAsync). Only ever asks the user for two things,
        /// each cached afterwards: nvngx_dlssnr.dll (existing machine-wide cache, same as Windows) and,
        /// if ambiguous, a Wine/Proton runner (cached per game on Game.DlssNrLinuxWrapperRunnerPath).</summary>
        /// <summary>Returns the game folder actually used (auto-detected or manually picked) alongside
        /// success, so a Mode B caller can reuse the exact same folder for the OptiScaler half that
        /// follows instead of resolving it separately — with isManualMode, that used to mean a second,
        /// independent file picker for OptiScaler right after this one for the mod, letting the user
        /// pick two different folders and split the install across both.</summary>
        private async Task<(bool Success, string? GameDir)> ExecuteLinuxWrapperInstallAsync(bool isModeB, bool isManualMode)
        {
            string? gameDir = null;
            string? gameExe = null;
            if (isManualMode)
            {
                // Same file picker as the main OptiScaler install's manual mode (ExecuteInstallAsync)
                // — lets the user point at the right copy of the game directly instead of trusting
                // auto-detection, for the exact same reasons that mode exists there (multiple copies
                // of a game, an install DetermineInstallDirectory can't find, etc).
                var files = await this.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions()
                {
                    Title = "Select Game Executable (Main .exe)",
                    AllowMultiple = false,
                    FileTypeFilter = new[]
                    {
                        new FilePickerFileType("Executable Files (*.exe)") { Patterns = new[] { "*.exe" } },
                        new FilePickerFileType("All files") { Patterns = new[] { "*.*" } },
                    }
                });
                if (files == null || !files.Any()) return (false, null); // User cancelled
                gameExe = files[0].Path.LocalPath;
                gameDir = System.IO.Path.GetDirectoryName(gameExe);
            }

            ShowLinuxWrapperInstallingStatus();
            try
            {
                // Shared with Quick/Bulk Install — see LinuxNrInstallHelper.InstallAsync.
                return await LinuxNrInstallHelper.InstallAsync(this, _game, _game.PendingDlssNrOnAmdVersion, isModeB,
                    gameDir, gameExe, SetLinuxWrapperStatusText);
            }
            finally
            {
                HideLinuxWrapperInstallingStatus();
                UpdateStatus();
            }
        }

        /// <summary>"Installing..." state while guentra's Linux fork installer runs in the background —
        /// same reasoning as ShowDanielModAutoInstallingStatus below (there's no window/console for the
        /// user to look at, so without this the click looks like it did nothing), but shown in the same
        /// BdProgress card every other install uses rather than as a bare status line, so it reads as
        /// one visual language with them. The bar runs indeterminate on purpose: guentra's installer is
        /// a headless subprocess that reports no incremental progress (--json suppresses even its own
        /// step output), so the only honest thing to show is "something is happening" plus the phase
        /// text SetLinuxWrapperStatusText writes. A first-ever run on the machine can take a while
        /// (downloads ROCm, ~3 GiB); every later run reuses that cache and finishes in seconds.</summary>
        private void ShowLinuxWrapperInstallingStatus()
        {
            var bdProgress = this.FindControl<Border>("BdProgress");
            var prgDownload = this.FindControl<ProgressBar>("PrgDownload");
            var btnInstall = this.FindControl<Button>("BtnInstall");
            var btnInstallManual = this.FindControl<Button>("BtnInstallManual");
            SetLinuxWrapperStatusText(GetResourceString("TxtSetupNrLinuxWrapperInstalling", "Installing (Linux fork)..."));
            if (prgDownload != null) prgDownload.IsIndeterminate = true;
            if (bdProgress != null) bdProgress.IsVisible = true;
            if (btnInstall != null) btnInstall.IsEnabled = false;
            if (btnInstallManual != null) btnInstallManual.IsEnabled = false;
        }

        /// <summary>Updates just the text inside the progress card above, so the user sees which real
        /// phase (download/extract/runner-detect/install) is currently running instead of one static
        /// message for the whole operation.</summary>
        private void SetLinuxWrapperStatusText(string text)
        {
            var txtProgressState = this.FindControl<TextBlock>("TxtProgressState");
            if (txtProgressState != null) txtProgressState.Text = text;
        }

        /// <summary>Counterpart to ShowLinuxWrapperInstallingStatus. Mode B re-shows the same card
        /// moments later for the OptiScaler half, which sets its own text and progress mode.</summary>
        private void HideLinuxWrapperInstallingStatus()
        {
            var bdProgress = this.FindControl<Border>("BdProgress");
            var prgDownload = this.FindControl<ProgressBar>("PrgDownload");
            if (prgDownload != null) prgDownload.IsIndeterminate = false;
            if (bdProgress != null) bdProgress.IsVisible = false;
        }

        /// <summary>Visual-only "installing..." state for the status area while Auto Install's headless
        /// process runs in the background — there's no window/console for the user to look at
        /// otherwise, so without this the click looks like it did nothing until it finishes or fails.
        /// Whatever this sets is overwritten by the next UpdateStatus() call (see caller's finally
        /// block), so nothing here needs to be reverted explicitly.</summary>
        private void ShowDanielModAutoInstallingStatus()
        {
            var txtStatus = this.FindControl<TextBlock>("TxtStatus");
            var statusIndicator = this.FindControl<Ellipse>("StatusIndicator");
            var btnInstall = this.FindControl<Button>("BtnInstall");
            var btnInstallManual = this.FindControl<Button>("BtnInstallManual");
            var installingText = GetResourceString("TxtSetupNrAutoInstalling", "Installing danielblnc's mod...");
            if (txtStatus != null) txtStatus.Text = installingText;
            // Same progress card as the Linux fork install (ShowLinuxWrapperInstallingStatus): the status
            // line alone was easy to miss during the Defender-exclusion pause and the headless installer.
            SetLinuxWrapperStatusText(installingText);
            if (this.FindControl<ProgressBar>("PrgDownload") is { } prgDownload) prgDownload.IsIndeterminate = true;
            if (this.FindControl<Border>("BdProgress") is { } bdProgress) bdProgress.IsVisible = true;
            if (statusIndicator != null) statusIndicator.Fill = new SolidColorBrush(Color.FromRgb(0xD4, 0xA0, 0x17));
            if (btnInstall != null) btnInstall.IsEnabled = false;
            if (btnInstallManual != null) btnInstallManual.IsEnabled = false;
        }

        /// <summary>Reverses whatever the daniel-mod install did to this game's folder. On Windows,
        /// deletes/restores straight from the manifest saved during that install (see
        /// DlssNrOnAmdService.TryFinishInstall/SaveDanielModManifest — shared by both the manual wizard
        /// and Auto Install) — same pattern GameInstallationService uses for OptiScaler's own uninstall,
        /// no re-download/re-run of danielblnc's installer needed since everything it touched is
        /// already tracked. On Linux, delegates to guentra's fork instead (see
        /// UninstallLinuxForkAsync) — this app never tracks a manifest for that install itself (see
        /// ExecuteLinuxWrapperInstallAsync), since the fork keeps its own transactional journal in the
        /// game folder and running its own uninstall is the only reliable way to reverse it. Shared by
        /// CmbSetupNr's "none" case and the dedicated "Uninstall mod" button (see BtnUninstall_Click),
        /// which just re-selects that tag to reach the same case rather than duplicating this.</summary>
        /// <summary>False only when the Linux fork's own uninstall failed — the mod is still in the
        /// game folder then, and the caller must keep it recorded as installed.</summary>
        private async Task<bool> UninstallDanielModOnly()
        {
            var gameDir = ResolveDanielModGameDir();
            if (gameDir == null) return true;

            // "Mod + OptiScaler": AMD-NR-bridge first, while OptiScaler.ini is still there to restore.
            if (_game.InstalledDlssNrOnAmdMode == AmdNrBridgeService.BridgeMode)
                AmdNrBridgeService.RemoveFromGame(_game, gameDir);

            if (!_platform.IsWindows())
                return await LinuxNrInstallHelper.UninstallAsync(this, _game, gameDir);

            _dlssNrService.RestoreFromManifest(gameDir);
            return true;
        }

        /// <summary>Runs guentra's own uninstall against <paramref name="gameDir"/> (see
        /// DlssNrLinuxWrapperService.RunUninstallAsync for why this — not our own manifest — is
        /// authoritative for what to restore), then removes this app's own extracted
        /// "dlssnr-linux-portable" installer folder, which guentra has no reason to know about. Re-
        /// extracts the cached tar.gz first if that folder isn't there anymore (e.g. the user deleted it
        /// by hand) — installer.py itself has to be present somewhere to run "uninstall" at all. Best-
        /// effort: logs and gives up quietly if even that fails (e.g. nothing was ever actually
        /// installed), since there's nothing more specific to tell the user beyond what UpdateStatus
        /// already shows.</summary>
        private Task<bool> UninstallLinuxForkAsync(string gameDir) =>
            LinuxNrInstallHelper.UninstallForkAsync(this, _game, gameDir);
    }
}
