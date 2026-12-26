using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Helpers;
using OptiscalerClient.Views.Presentation;

namespace OptiscalerClient.Views;

public partial class BulkInstallWindow
{
    private void GameItem_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BulkGameItem.IsSelected))
        {
            UpdateSelectionCount();
            UpdateSelectAllCheckbox();
        }
    }

    private void UpdateSelectionCount()
    {
        var selectedCount = _gameItems.Count(g => g.IsSelected && g.CanInstall);
        var txtCount = this.FindControl<TextBlock>("TxtSelectionCount");
        var btnInstall = this.FindControl<Button>("BtnInstall");

        if (txtCount != null)
        {
            txtCount.Text = selectedCount == 1
                ? GetResourceString("TxtBulkSelectedOne", "1 game selected")
                : string.Format(GetResourceString("TxtBulkSelectedFormat", "{0} games selected"), selectedCount);
        }

        if (btnInstall != null)
        {
            // DLL-swap mode: OptiScaler version is "None". Mirrors ManageGameWindow's
            // UpdateInstallButtonsForSwapState — Opti=None & Extras=none has nothing to do
            // (greyed out), Opti=None & Extras=version relabels to a swap action.
            var cmbOptiVersion = this.FindControl<ComboBox>("CmbOptiVersion");
            var cmbExtrasVersion = this.FindControl<ComboBox>("CmbExtrasVersion");
            var optiTag = (cmbOptiVersion?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            var extrasTag = (cmbExtrasVersion?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            bool optiIsNone = string.Equals(optiTag, "none", StringComparison.OrdinalIgnoreCase);
            bool extrasIsNone = string.IsNullOrEmpty(extrasTag) || string.Equals(extrasTag, "none", StringComparison.OrdinalIgnoreCase);
            // Setup NR "Mod only" installs danielblnc's standalone mod and locks every other
            // option, so a stale "None" left in the version combo must not disable the button.
            bool setupNrOnly = SelectedSetupNrMode == "daniel-only";
            bool swapMode = !setupNrOnly && optiIsNone && !extrasIsNone;
            bool blockedMode = !setupNrOnly && optiIsNone && extrasIsNone;

            if (swapMode)
            {
                btnInstall.Content = selectedCount == 0
                    ? GetResourceString("TxtBulkSwapDll", "Swap DLL")
                    : selectedCount == 1
                        ? GetResourceString("TxtBulkSwapDllOne", "Swap DLL on 1 game")
                        : string.Format(GetResourceString("TxtBulkSwapDllGamesFormat", "Swap DLL on {0} games"), selectedCount);
            }
            else
            {
                btnInstall.Content = selectedCount == 0
                    ? GetResourceString("TxtBulkInstallSelected", "Install Selected")
                    : selectedCount == 1
                        ? GetResourceString("TxtBulkInstallOne", "Install 1 game")
                        : string.Format(GetResourceString("TxtBulkInstallGamesFormat", "Install {0} games"), selectedCount);
            }
            btnInstall.IsEnabled = selectedCount > 0 && !_isInstalling && !blockedMode;
        }
    }

    private void UpdateSelectAllCheckbox()
    {
        var chkSelectAll = this.FindControl<CheckBox>("ChkSelectAll");
        if (chkSelectAll == null) return;

        var selectableGames = _gameItems.Where(g => g.CanInstall).ToList();
        if (selectableGames.Count == 0)
        {
            chkSelectAll.IsChecked = false;
            return;
        }

        var selectedCount = selectableGames.Count(g => g.IsSelected);

        if (selectedCount == 0)
            chkSelectAll.IsChecked = false;
        else if (selectedCount == selectableGames.Count)
            chkSelectAll.IsChecked = true;
        else
            chkSelectAll.IsChecked = null; // Indeterminate state
    }

    private void ChkSelectAll_Click(object? sender, RoutedEventArgs e)
    {
        var chkSelectAll = sender as CheckBox;
        if (chkSelectAll == null) return;

        bool shouldSelect = chkSelectAll.IsChecked == true;

        foreach (var item in _gameItems.Where(g => g.CanInstall))
        {
            item.IsSelected = shouldSelect;
        }
    }

    /// <summary>
    /// Batch counterpart to ManageGameWindow.ExecuteDllSwapAsync — replaces the FSR 4 Swap DLL
    /// directly in each selected game's folder, without installing OptiScaler. Auto-detection only
    /// (no per-game manual file picker makes sense in a batch context). If none of
    /// Fsr4Int8DllHelper.SwapTargetFileNames exists yet, the DLL is still copied in under its
    /// current canonical name — a game is only skipped for a real failure (missing directory,
    /// download error, no RDNA2 companion available), never just because there was nothing to
    /// overwrite.
    /// </summary>
    private async Task RunBulkDllSwapAsync(List<BulkGameItem> selectedGames, string extrasVersion)
    {
        _isInstalling = true;

        var btnInstall = this.FindControl<Button>("BtnInstall");
        var btnCancel = this.FindControl<Button>("BtnCancel");
        var progressSection = this.FindControl<Border>("ProgressSection");
        var txtProgressStatus = this.FindControl<TextBlock>("TxtProgressStatus");
        var txtProgressCount = this.FindControl<TextBlock>("TxtProgressCount");
        var progressBar = this.FindControl<ProgressBar>("ProgressBar");

        if (btnInstall != null) btnInstall.IsEnabled = false;
        if (btnCancel != null) btnCancel.IsEnabled = false;
        if (progressSection != null) progressSection.IsVisible = true;

        int totalGames = selectedGames.Count;
        int currentGame = 0;
        int swappedCount = 0;
        int skippedCount = 0;

        foreach (var gameItem in selectedGames)
        {
            currentGame++;

            if (txtProgressStatus != null)
                txtProgressStatus.Text = string.Format(
                    GetResourceString("TxtBulkSwappingFsr4Format", "Swapping FSR 4 Swap DLL for {0}..."),
                    gameItem.Name);
            if (txtProgressCount != null)
                txtProgressCount.Text = $"{currentGame} / {totalGames}";
            if (progressBar != null)
                progressBar.Value = (currentGame - 1) * 100.0 / totalGames;

            try
            {
                var gameDir = _installService.DetermineInstallDirectory(gameItem.Game);
                if (string.IsNullOrEmpty(gameDir) || !System.IO.Directory.Exists(gameDir))
                {
                    DebugWindow.Log($"[BulkInstall][DllSwap] Could not determine game directory for {gameItem.Name}, skipping.");
                    skippedCount++;
                    continue;
                }

                // Null only when none of the known names exist yet — filled in below with the
                // downloaded package's own filename, never a forced/renamed one.
                string? targetPath = Fsr4Int8DllHelper.FindSwapTargetIn(gameDir,
                    _componentService.UsesLegacyFsr4Int8Fallback(extrasVersion));

                // The RDNA2 companion (amdxc64.dll) has its own separate source and can be absent
                // for a given version — everything else comes from the regular Extras package.
                // targetPath is only null here for "nothing found", which is never the RDNA2
                // companion case (that requires an existing amdxc64.dll to have been found).
                var targetFileName = targetPath != null ? System.IO.Path.GetFileName(targetPath) : null;
                List<(string TargetPath, string SourceContentPath)> filesToSwap;
                if (targetFileName != null && string.Equals(targetFileName, Fsr4Int8DllHelper.CustomRdna2FileName, StringComparison.OrdinalIgnoreCase))
                {
                    if (!_componentService.UsesLegacyFsr4Int8Fallback(extrasVersion))
                    {
                        skippedCount++;
                        continue;
                    }
                    var rdna2Path = _componentService.GetCachedCustomAmdxc64Path(extrasVersion);
                    if (rdna2Path == null)
                    {
                        DebugWindow.Log($"[BulkInstall][DllSwap] FSR 4 Swap v{extrasVersion} has no amdxc64.dll replacement for {gameItem.Name}, skipping.");
                        skippedCount++;
                        continue;
                    }
                    filesToSwap = new() { (targetPath!, rdna2Path) };
                }
                else
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (txtProgressStatus != null) txtProgressStatus.Text = string.Format(
                            GetResourceString("TxtBulkDownloadingFsr4Format", "Downloading FSR4 v{0} for {1}..."),
                            extrasVersion, gameItem.Name);
                        if (progressBar != null) progressBar.IsIndeterminate = false;
                    });

                    var extrasProgress = new Progress<double>(p =>
                        Dispatcher.UIThread.Post(() => { if (progressBar != null) progressBar.Value = p; }));
                    var packagedFiles = await _componentService.GetExtrasPackagedFileNamesAsync(extrasVersion, extrasProgress);
                    if (packagedFiles.Count == 0)
                    {
                        DebugWindow.Log($"[BulkInstall][DllSwap] FSR4 v{extrasVersion} package has no recognized file for {gameItem.Name}, skipping.");
                        skippedCount++;
                        continue;
                    }

                    // Batch context: no per-game picker, so either every recognized file in the
                    // package is swapped/copied (default), or the fixed set configured in FSR 4 Swap
                    // Options (Settings) when the user chose "Choose default values" — see
                    // ExecuteDllSwapAsync in ManageGameWindow for the interactive per-file choice used
                    // outside bulk mode.
                    var cacheDir = _componentService.GetExtrasDllCachePath(extrasVersion);
                    var candidates = Fsr4Int8DllHelper.BuildSwapCandidates(GameInstallationService.ResolveExtrasRoot(gameDir), cacheDir, packagedFiles);
                    // Only filtered when there's an actual choice to make, same guard as
                    // ManageGameWindow — a single-file package must not be filtered away by a
                    // defaults list that happens not to list it.
                    if (candidates.Count > 1 && !_componentService.Config.Fsr4SwapAskEveryTime)
                        candidates = Fsr4Int8DllHelper.FilterCandidatesByDefaultKeys(candidates, _componentService.Config.Fsr4SwapDefaultFileKeys);

                    if (candidates.Count == 0)
                    {
                        DebugWindow.Log($"[BulkInstall][DllSwap] No files selected to swap for {gameItem.Name} (check FSR 4 Swap Options), skipping.");
                        skippedCount++;
                        continue;
                    }
                    filesToSwap = candidates;
                }

                Dispatcher.UIThread.Post(() =>
                {
                    if (txtProgressStatus != null) txtProgressStatus.Text = string.Format(
                        GetResourceString("TxtBulkSwappingDllFormat", "Swapping DLL for {0}..."),
                        gameItem.Name);
                    if (progressBar != null) progressBar.IsIndeterminate = true;
                });

                await Task.Run(() => _installService.SwapFsr4Dll(gameItem.Game, gameDir, filesToSwap, extrasVersion));

                Dispatcher.UIThread.Post(() => { if (progressBar != null) progressBar.IsIndeterminate = false; });

                gameItem.IsInstalled = true;
                gameItem.CanInstall = false;
                gameItem.IsSelected = false;
                swappedCount++;
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[BulkInstall][DllSwap] Failed to swap DLL for {gameItem.Name}: {ex.Message}");
                skippedCount++;
                Dispatcher.UIThread.Post(() => { if (progressBar != null) progressBar.IsIndeterminate = false; });
            }

            await Task.Delay(100);
        }

        if (progressBar != null)
            progressBar.Value = 100;

        await Task.Delay(500);

        _isInstalling = false;

        if (progressSection != null) progressSection.IsVisible = false;
        if (btnCancel != null) btnCancel.IsEnabled = true;

        UpdateSelectionCount();

        var summary = skippedCount > 0
            ? string.Format(GetResourceString("TxtBulkDllSwapSummarySkippedFormat",
                "Swapped the FSR 4 Swap DLL on {0} game(s). Skipped {1} game(s) with no matching DLL to replace."),
                swappedCount, skippedCount)
            : string.Format(GetResourceString("TxtBulkDllSwapSummaryFormat",
                "Swapped the FSR 4 Swap DLL on {0} game(s)."), swappedCount);
        await new ConfirmDialog(this, GetResourceString("TxtBulkDllSwapCompleteTitle", "Bulk DLL Swap Complete"),
            summary, isAlert: true).ShowDialog<bool>(this);

        Close();
    }

    private void BtnCancel_Click(object? sender, RoutedEventArgs e)
    {
        if (!_isInstalling)
        {
            Close();
        }
    }

    private void BtnClose_Click(object? sender, RoutedEventArgs e)
    {
        if (!_isInstalling)
        {
            Close();
        }
    }

    private void CmbOptiVersion_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        UpdateCheckboxStatesForVersion(sender as ComboBox);
        UpdateSelectionCount();
    }
}
