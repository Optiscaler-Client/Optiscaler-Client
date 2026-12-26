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
        /// Shows the "which files to swap/copy" overlay when a package has more than one recognized
        /// file, and awaits the user's checked selection (Tag = target file name). Returns null if
        /// the user cancels, or the list of chosen target file names on confirm (never empty on
        /// confirm — the button only enables once at least one box is checked... actually it's left
        /// enabled and an empty confirm is treated as an implicit cancel by the caller).
        /// </summary>
        private Task<List<string>?> ShowFsr4SwapSelectionAsync(List<(string FileName, string EffectLabel, bool ExistsAtDestination)> options)
        {
            var panel = this.FindControl<StackPanel>("PnlFsr4SwapFileOptions");
            var overlay = this.FindControl<Grid>("BdFsr4SwapSelection");
            if (panel == null || overlay == null)
                return Task.FromResult<List<string>?>(options.Select(o => o.FileName).ToList());

            var textPrimary = Application.Current?.FindResource("BrTextPrimary") as IBrush ?? Brushes.White;
            var textSecondary = Application.Current?.FindResource("BrTextSecondary") as IBrush ?? Brushes.Gray;

            panel.Children.Clear();
            foreach (var opt in options)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(new TextBlock { Text = opt.EffectLabel, FontWeight = Avalonia.Media.FontWeight.SemiBold, Foreground = textPrimary, VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(new TextBlock { Text = opt.FileName, FontSize = 11, Foreground = textSecondary, VerticalAlignment = VerticalAlignment.Center });
                row.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(Color.Parse(opt.ExistsAtDestination ? "#D97706" : "#16A34A")),
                    Padding = new Thickness(5, 1),
                    Child = new TextBlock
                    {
                        Text = opt.ExistsAtDestination ? "REPLACE" : "COPY",
                        FontSize = 10,
                        Foreground = Brushes.White,
                        FontWeight = Avalonia.Media.FontWeight.Bold,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                });

                panel.Children.Add(new CheckBox { IsChecked = true, Content = row, Tag = opt.FileName });
            }

            overlay.IsVisible = true;
            _fsr4SwapSelectionTcs = new TaskCompletionSource<List<string>?>();
            return _fsr4SwapSelectionTcs.Task;
        }

        private async void BtnFsr4SwapOpenSettings_Click(object? sender, PointerPressedEventArgs e)
        {
            try
            {
                try
                {
                    var dialog = new ManageDefaultVersionsWindow(this, AppServices.Components);
                    await dialog.ShowDialog<bool?>(this);
                }
                catch (Exception ex) { DebugWindow.Log($"[ManageGame] FSR 4 Swap Options dialog failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnFsr4SwapOpenSettings_Click));
            }
        }

        private void BtnFsr4SwapSelectionCancel_Click(object sender, RoutedEventArgs e)
        {
            var overlay = this.FindControl<Grid>("BdFsr4SwapSelection");
            if (overlay != null) overlay.IsVisible = false;
            _fsr4SwapSelectionTcs?.TrySetResult(null);
            _fsr4SwapSelectionTcs = null;
        }

        private void BtnFsr4SwapSelectionConfirm_Click(object sender, RoutedEventArgs e)
        {
            var overlay = this.FindControl<Grid>("BdFsr4SwapSelection");
            var panel = this.FindControl<StackPanel>("PnlFsr4SwapFileOptions");
            if (overlay != null) overlay.IsVisible = false;

            var selected = panel?.Children.OfType<CheckBox>()
                .Where(c => c.IsChecked == true)
                .Select(c => c.Tag as string)
                .Where(s => s != null)
                .Select(s => s!)
                .ToList() ?? new List<string>();

            _fsr4SwapSelectionTcs?.TrySetResult(selected);
            _fsr4SwapSelectionTcs = null;
        }

        /// <summary>
        /// The whole point of "Opti = None + Extras = version" mode: replace/copy the FSR4 file(s)
        /// already sitting in (or missing from) the game folder with the selected build, without
        /// touching OptiScaler, the profile, injection method, or any other selected component. Backs
        /// originals up through the same external store InstallOptiScaler/UninstallOptiScaler use, so a
        /// later Uninstall/"Restore original DLL" reverts it — see context/plans/fsr4_dll_swap_plan.md.
        /// A package containing more than one recognized file (FidelityFX SDK 2.0+ split-effect DLLs)
        /// prompts the user to choose which of them to swap/copy.
        /// </summary>
        private async Task ExecuteDllSwapAsync(bool isManualMode, string extrasVersion, string? overrideGameDir = null)
        {
            var btnInstall = this.FindControl<Button>("BtnInstall");
            var btnInstallManual = this.FindControl<Button>("BtnInstallManual");
            var bdProgress = this.FindControl<Border>("BdProgress");
            var prgDownload = this.FindControl<ProgressBar>("PrgDownload");
            var txtProgressState = this.FindControl<TextBlock>("TxtProgressState");

            try
            {
                var componentService = AppServices.Components;
                var installService = AppServices.Installations;

                // Reused as-is by the "daniel-only" call site (see ExecuteInstallAsync) so the swap
                // always lands in the exact folder the mod itself was just installed into, instead of
                // resolving it a second time — every other caller leaves this null and keeps the
                // original auto-detect behavior.
                var gameDir = overrideGameDir ?? installService.DetermineInstallDirectory(_game);
                if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir))
                {
                    await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                        "Could not automatically detect the game directory.").ShowDialog<object>(this);
                    return;
                }

                // Null only in auto mode when nothing was found to replace — filled in below with
                // the downloaded package's own filename once we know it, so we never rename a DLL
                // to some other known name; we just place it under whatever name it actually has.
                string? targetPath;
                if (isManualMode)
                {
                    var files = await this.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions()
                    {
                        Title = "Select the original DLL to replace",
                        AllowMultiple = false,
                        SuggestedStartLocation = await this.StorageProvider.TryGetFolderFromPathAsync(gameDir),
                        FileTypeFilter = new[]
                        {
                            new FilePickerFileType("DLL Files (*.dll)") { Patterns = new[] { "*.dll" } }
                        }
                    });

                    if (files == null || !files.Any()) return; // User cancelled
                    targetPath = files[0].Path.LocalPath;

                    // Backups are stored by path relative to gameDir (BackupStoreService) — a file
                    // outside that tree has no sensible relative path to restore to later.
                    var fullGameDir = System.IO.Path.GetFullPath(gameDir).TrimEnd(System.IO.Path.DirectorySeparatorChar);
                    var fullTargetDir = System.IO.Path.GetFullPath(System.IO.Path.GetDirectoryName(targetPath) ?? "");
                    if (!fullTargetDir.StartsWith(fullGameDir, StringComparison.OrdinalIgnoreCase))
                    {
                        await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                            GetResourceString("TxtSwapDllOutsideGameFolder", "The selected file must be inside the game folder.")).ShowDialog<object>(this);
                        return;
                    }
                }
                else
                {
                    // If none of the known names exist yet, there's nothing to "swap" against — the
                    // copy still happens below, under whatever filename the downloaded package itself
                    // uses (never a forced/renamed one), tracked as a created file so uninstall
                    // deletes it instead of trying to "restore" an original that never existed.
                    targetPath = Fsr4Int8DllHelper.FindSwapTargetIn(gameDir,
                        componentService.UsesLegacyFsr4Int8Fallback(extrasVersion));
                }

                if (btnInstall != null) btnInstall.IsEnabled = false;
                if (btnInstallManual != null) btnInstallManual.IsEnabled = false;
                Dispatcher.UIThread.Post(() =>
                {
                    if (bdProgress != null) bdProgress.IsVisible = true;
                    if (txtProgressState != null) txtProgressState.Text = $"Downloading FSR4 v{extrasVersion}...";
                    if (prgDownload != null) prgDownload.IsIndeterminate = false;
                });

                // The RDNA2 companion (amdxc64.dll) has its own separate source and can be absent
                // for a given version — everything else comes from the regular Extras package,
                // regardless of how the target was found (auto or manual). targetPath is only null
                // here for "nothing found" auto mode, which is never the RDNA2 companion case (that
                // requires an existing amdxc64.dll to have been found).
                var targetFileName = targetPath != null ? System.IO.Path.GetFileName(targetPath) : null;
                List<(string TargetPath, string SourceContentPath)> filesToSwap;

                if (targetFileName != null && string.Equals(targetFileName, Fsr4Int8DllHelper.CustomRdna2FileName, StringComparison.OrdinalIgnoreCase))
                {
                    if (!componentService.UsesLegacyFsr4Int8Fallback(extrasVersion))
                        throw new InvalidOperationException("amdxc64.dll can only be replaced with an INT8 package.");
                    var rdna2Path = componentService.GetCachedCustomAmdxc64Path(extrasVersion);
                    if (rdna2Path == null)
                    {
                        Dispatcher.UIThread.Post(() => { if (bdProgress != null) bdProgress.IsVisible = false; });
                        await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                            GetResourceString("TxtSwapDllNoRdna2Companion",
                                "This FSR 4 Swap version doesn't include a replacement for amdxc64.dll. Pick a different version or target file.")
                        ).ShowDialog<object>(this);
                        return;
                    }
                    filesToSwap = new() { (targetPath!, rdna2Path) };
                }
                else if (isManualMode)
                {
                    // Manual mode is about forcing ANY arbitrary existing file (any name) to be
                    // replaced with the package's content — not about picking among several packaged
                    // files by name — so it keeps its original single-file behavior unchanged.
                    var extrasProgress = new Progress<double>(p =>
                        Dispatcher.UIThread.Post(() => { if (prgDownload != null) prgDownload.Value = p; }));
                    var sourcePath = await componentService.DownloadExtrasDllAsync(extrasVersion, extrasProgress);
                    filesToSwap = new() { (targetPath!, sourcePath) };
                }
                else
                {
                    var extrasProgress = new Progress<double>(p =>
                        Dispatcher.UIThread.Post(() => { if (prgDownload != null) prgDownload.Value = p; }));
                    var packagedFiles = await componentService.GetExtrasPackagedFileNamesAsync(extrasVersion, extrasProgress);
                    if (packagedFiles.Count == 0)
                        throw new InvalidOperationException("This FSR4 version doesn't contain any recognized file.");

                    var cacheDir = componentService.GetExtrasDllCachePath(extrasVersion);
                    var candidates = Fsr4Int8DllHelper.BuildSwapCandidates(GameInstallationService.ResolveExtrasRoot(gameDir), cacheDir, packagedFiles);

                    if (candidates.Count > 1 && componentService.Config.Fsr4SwapAskEveryTime)
                    {
                        Dispatcher.UIThread.Post(() => { if (bdProgress != null) bdProgress.IsVisible = false; });
                        var options = candidates.Select(c => (
                            FileName: System.IO.Path.GetFileName(c.TargetPath),
                            EffectLabel: Fsr4Int8DllHelper.GetEffectDisplayName(System.IO.Path.GetFileName(c.SourceContentPath)),
                            ExistsAtDestination: File.Exists(c.TargetPath)
                        )).ToList();

                        var chosen = await ShowFsr4SwapSelectionAsync(options);
                        if (chosen == null || chosen.Count == 0) return; // Cancelled, or nothing checked

                        candidates = candidates
                            .Where(c => chosen.Contains(System.IO.Path.GetFileName(c.TargetPath), StringComparer.OrdinalIgnoreCase))
                            .ToList();
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (bdProgress != null) bdProgress.IsVisible = true;
                            if (prgDownload != null) prgDownload.IsIndeterminate = true;
                        });
                    }
                    else if (candidates.Count > 1)
                    {
                        // "Choose default values" configured in FSR 4 Swap Options — apply the
                        // pre-selected files silently instead of asking every time.
                        candidates = Fsr4Int8DllHelper.FilterCandidatesByDefaultKeys(candidates, componentService.Config.Fsr4SwapDefaultFileKeys);
                        if (candidates.Count == 0)
                        {
                            Dispatcher.UIThread.Post(() => { if (bdProgress != null) bdProgress.IsVisible = false; });
                            await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                                GetResourceString("TxtFsr4SwapNoDefaultsConfigured",
                                    "No files are selected in FSR 4 Swap Options (Settings). Check at least one file there, or switch it back to \"Ask me every time\".")
                            ).ShowDialog<object>(this);
                            return;
                        }
                    }

                    filesToSwap = candidates;
                    targetFileName = string.Join(", ", candidates.Select(c => System.IO.Path.GetFileName(c.TargetPath)));
                }

                Dispatcher.UIThread.Post(() =>
                {
                    if (txtProgressState != null) txtProgressState.Text = "Swapping DLL...";
                    if (prgDownload != null) prgDownload.IsIndeterminate = true;
                });

                var swapResult = await Task.Run(() => installService.SwapFsr4Dll(_game, gameDir, filesToSwap, extrasVersion));

                NeedsScan = true;
                UpdateStatus();
                LoadComponents();

                Dispatcher.UIThread.Post(() => { if (bdProgress != null) bdProgress.IsVisible = false; });

                var successFormat = GetResourceString("TxtSwapDllSuccessFormat", "FSR4 v{0} swapped into {1}.");
                await ShowToastAsync(string.Format(successFormat, extrasVersion, string.Join(", ", swapResult.TargetFileNames)));
            }
            catch (Exception ex)
            {
                Dispatcher.UIThread.Post(() => { if (bdProgress != null) bdProgress.IsVisible = false; });
                await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                    UserErrorFormatter.Format(GetResourceString("TxtDllSwapFailedFormat", "DLL swap failed: {0}"), ex))
                    .ShowDialog<object>(this);
            }
            finally
            {
                UpdateInstallButtonsForSwapState();
            }
        }

        private Task<string> ShowCorruptInstallWarningAsync()
        {
            _corruptInstallTcs = new TaskCompletionSource<string>();
            var bd = this.FindControl<Grid>("BdConfirmCorruptInstall");
            if (bd != null) bd.IsVisible = true;
            return _corruptInstallTcs.Task;
        }

        private void BtnCorruptCancel_Click(object sender, RoutedEventArgs e)
        {
            var bd = this.FindControl<Grid>("BdConfirmCorruptInstall");
            if (bd != null) bd.IsVisible = false;
            _corruptInstallTcs?.TrySetResult("cancel");
            _corruptInstallTcs = null;
        }

        private void BtnCorruptClean_Click(object sender, RoutedEventArgs e)
        {
            // Close the corrupt-install modal and open the cleanup modal so the user can
            // choose which sensitive files to include. The TCS is NOT resolved yet —
            // BtnConfirmFolderCleanupYes/No_Click will resolve it once the user decides.
            var bd = this.FindControl<Grid>("BdConfirmCorruptInstall");
            if (bd != null) bd.IsVisible = false;

            _cleanupIsPreInstall = true;

            // Open the cleanup modal (same path as BtnFolderCleanup_Click).
            var sensitiveNames = new[]
            {
                "ChkSensitive_amd_fidelityfx_dx12", "ChkSensitive_amd_fidelityfx_fg_dx12",
                "ChkSensitive_amd_fidelityfx_vk",   "ChkSensitive_dxgi",
                "ChkSensitive_libxell",              "ChkSensitive_libxess",
                "ChkSensitive_libxess_dx11",         "ChkSensitive_libxess_fg",
            };
            foreach (var name in sensitiveNames)
            {
                var chk = this.FindControl<CheckBox>(name);
                if (chk != null) chk.IsChecked = false;
            }
            var chkAll = this.FindControl<CheckBox>("ChkSensitiveSelectAll");
            if (chkAll != null) chkAll.IsChecked = false;

            var bdCleanup = this.FindControl<Grid>("BdConfirmFolderCleanup");
            if (bdCleanup != null) bdCleanup.IsVisible = true;
        }

        private void BtnCorruptContinue_Click(object sender, RoutedEventArgs e)
        {
            var bd = this.FindControl<Grid>("BdConfirmCorruptInstall");
            if (bd != null) bd.IsVisible = false;
            _corruptInstallTcs?.TrySetResult("continue");
            _corruptInstallTcs = null;
        }

        private void BtnConfirmUninstallNo_Click(object sender, RoutedEventArgs e)
        {
            var bdConfirmUninstall = this.FindControl<Grid>("BdConfirmUninstall");
            if (bdConfirmUninstall != null) bdConfirmUninstall.IsVisible = false;

            var btnInstall = this.FindControl<Button>("BtnInstall");
            var btnInstallManual = this.FindControl<Button>("BtnInstallManual");
            var btnUninstall = this.FindControl<Button>("BtnUninstall");

            if (btnInstall != null) btnInstall.IsEnabled = true;
            if (btnInstallManual != null) btnInstallManual.IsEnabled = true;
            if (btnUninstall != null) btnUninstall.IsEnabled = true;
        }

        private async void BtnConfirmUninstallYes_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var bdConfirmUninstall = this.FindControl<Grid>("BdConfirmUninstall");
                    if (bdConfirmUninstall != null) bdConfirmUninstall.IsVisible = false;

                    var btnInstall = this.FindControl<Button>("BtnInstall");
                    var btnInstallManual = this.FindControl<Button>("BtnInstallManual");
                    var btnUninstall = this.FindControl<Button>("BtnUninstall");

                    if (btnInstall != null) btnInstall.IsEnabled = true;
                    if (btnInstallManual != null) btnInstallManual.IsEnabled = true;
                    if (btnUninstall != null) btnUninstall.IsEnabled = true;

                    // danielblnc's mod-only install: re-selecting "none" on CmbSetupNr is exactly the
                    // existing uninstall flow (see CmbSetupNr_SelectionChanged's "none" case), so route
                    // there instead of running the OptiScaler-specific UninstallOptiScaler below.
                    if (_game.IsDlssNrOnAmdInstalled && _game.InstalledDlssNrOnAmdMode == "daniel-only")
                    {
                        SelectCmbSetupNrTag("none");
                        return;
                    }

                    // Mode B (daniel-and-opti): the mod has its own manifest (gameDir + "::dlssnr", never
                    // touched by UninstallOptiScaler below) — restore it first, while OptiScaler's manifest
                    // still exists, so RestoreFromManifest's shared-file check (see DlssNrOnAmdService) can
                    // still see it. Otherwise the mod's setup.exe/nvngx/weights/proxy DLL/logs are left
                    // behind and IsDlssNrOnAmdInstalled never clears.
                    if (_game.IsDlssNrOnAmdInstalled && _game.InstalledDlssNrOnAmdMode == "daniel-and-opti")
                    {
                        if (!await UninstallDanielModOnly()) return;
                        _game.IsDlssNrOnAmdInstalled = false;
                        _game.DlssNrOnAmdVersion = null;
                        _game.InstalledDlssNrOnAmdMode = null;
                        // Put the selector back to "none" to match what just happened, exactly like the
                        // daniel-only route above does. Without this it kept displaying "Mod + OptiScaler"
                        // while PendingDlssNrOnAmdMode stayed null (the successful install cleared it), so
                        // the very next Install silently skipped the whole mod step — ExecuteInstallAsync
                        // keys off that field — and installed OptiScaler alone: no "Installing (Linux
                        // fork)", no launch-command dialog, and a game that then wouldn't start at all
                        // because its launch options still pointed at the uninstalled fork's launch.sh.
                        // Safe to re-enter CmbSetupNr_SelectionChanged's "none" case here: the flags it
                        // checks to decide whether to run an uninstall are already cleared above.
                        SelectCmbSetupNrTag("none");
                    }

                    // DLSS FG for RTX 20/30 has its own record, never touched by UninstallOptiScaler below.
                    if (!await UninstallDlssgSm86WithMainAsync()) return;

                    // Capture before UninstallOptiScaler runs — it resets both flags on _game.
                    bool isRestoreDllOnly = !_game.IsOptiscalerInstalled && _game.IsFsr4DllSwapped;

                    var installService = AppServices.Installations;
                    var result = installService.UninstallOptiScaler(_game);

                    NeedsScan = true;
                    UpdateStatus();
                    LoadComponents();

                    if (result.RemainingSensitiveFiles.Count > 0)
                    {
                        // These files could be native to the game, so uninstall deliberately left
                        // them - but leaving that unexplained just looks like a broken uninstall.
                        var remainingTitle = isRestoreDllOnly
                            ? GetResourceString("TxtRestoreDllResidueTitle", "Original DLL Restored")
                            : GetResourceString("TxtOptiUninstallResidueTitle", "OptiScaler Uninstalled");
                        var remainingFormat = isRestoreDllOnly
                            ? GetResourceString("TxtRestoreDllResidueMsg",
                                "The original DLL was restored, but {0} file(s) that could belong to the game were left behind as a precaution:\n\n{1}\n\nIf you're sure the game didn't ship these, use \"Folder Cleanup\" to remove them.")
                            : GetResourceString("TxtOptiUninstallResidueMsg",
                                "OptiScaler was uninstalled, but {0} file(s) that could belong to the game were left behind as a precaution:\n\n{1}\n\nIf you're sure the game didn't ship these, use \"Folder Cleanup\" to remove them.");
                        var fileList = string.Join("\n", result.RemainingSensitiveFiles.Select(f => $"• {f}"));
                        var remainingMsg = string.Format(remainingFormat, result.RemainingSensitiveFiles.Count, fileList);
                        await new ConfirmDialog(this, remainingTitle, remainingMsg).ShowDialog<object>(this);
                    }
                    else
                    {
                        var successMsg = isRestoreDllOnly
                            ? GetResourceString("TxtRestoreDllSuccess", "Original DLL restored successfully.")
                            : GetResourceString("TxtOptiUninstallSuccess", "OptiScaler uninstalled successfully.");
                        await ShowToastAsync(successMsg);
                    }
                }
                catch (Exception ex)
                {
                    var failFormat = GetResourceString("TxtOptiUninstallFail", "Uninstall failed: {0}");
                    var titleMsg = GetResourceString("TxtError", "Error");
                    await new ConfirmDialog(this, titleMsg, string.Format(failFormat, UserErrorFormatter.Describe(ex))).ShowDialog<object>(this);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnConfirmUninstallYes_Click));
            }
        }

        private static readonly TimeSpan ToastDuration = TimeSpan.FromMilliseconds(3500);

        private int _toastCallId;
    }
}
