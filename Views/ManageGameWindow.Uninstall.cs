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
        private void BtnUninstall_Click(object sender, RoutedEventArgs e)
        {
            var bdConfirmUninstall = this.FindControl<Grid>("BdConfirmUninstall");
            if (bdConfirmUninstall != null) bdConfirmUninstall.IsVisible = true;

            // This same button/modal also handles "Restore original DLL" (bare swap, no OptiScaler
            // — see UpdateStatus) and uninstalling danielblnc's mod-only install. Swap the copy to
            // match what's actually about to happen instead of always talking about uninstalling
            // OptiScaler. (An interrupted Setup NR run never reaches here — UpdateStatus's
            // CleanupOrphanedDanielModStage clears it silently before this button is ever clickable.)
            bool isDanielModOnlyInstalled = _game.IsDlssNrOnAmdInstalled && _game.InstalledDlssNrOnAmdMode == "daniel-only";
            bool isRestoreDllOnly = !isDanielModOnlyInstalled && !_game.IsOptiscalerInstalled && _game.IsFsr4DllSwapped;
            var txtTitle = this.FindControl<TextBlock>("TxtConfirmUninstallTitleBlock");
            var txtMsg = this.FindControl<TextBlock>("TxtConfirmUninstallMsgBlock");
            var btnYes = this.FindControl<Button>("BtnConfirmUninstallYes");
            if (isDanielModOnlyInstalled)
            {
                if (txtTitle != null) txtTitle.Text = GetResourceString("TxtSetupNrUninstallModConfirmTitle", "Uninstall mod?");
                if (txtMsg != null) txtMsg.Text = GetResourceString("TxtSetupNrUninstallModConfirmMsg", "Are you sure you want to uninstall danielblnc's mod?\nOnly backed-up original files will be restored.");
                if (btnYes != null) btnYes.Content = GetResourceString("TxtSetupNrUninstallModConfirmBtn", "✕ Uninstall mod");
            }
            else if (isRestoreDllOnly)
            {
                if (txtTitle != null) txtTitle.Text = GetResourceString("TxtConfirmRestoreDllTitle", "Confirm Restore");
                if (txtMsg != null) txtMsg.Text = GetResourceString("TxtConfirmRestoreDllMsg", "Are you sure you want to restore the original DLL?\nThe swapped FSR 4 Swap DLL will be replaced back with the backed-up original.");
                if (btnYes != null) btnYes.Content = GetResourceString("TxtRestoreOriginalDll", "↺ Restore original DLL");
            }
            else
            {
                if (txtTitle != null) txtTitle.Text = GetResourceString("TxtConfirmUninstallTitle", "Confirm Uninstall");
                if (txtMsg != null) txtMsg.Text = GetResourceString("TxtConfirmUninstallMsg", "Are you sure you want to uninstall OptiScaler?\nOnly backed-up original files will be restored.");
                if (btnYes != null) btnYes.Content = GetResourceString("TxtUninstall", "✕ Uninstall");
            }
            AdjustDlssgSm86UninstallConfirm(txtTitle, txtMsg, btnYes);

            var btnInstall = this.FindControl<Button>("BtnInstall");
            var btnInstallManual = this.FindControl<Button>("BtnInstallManual");
            var btnUninstall = this.FindControl<Button>("BtnUninstall");

            if (btnInstall != null) btnInstall.IsEnabled = false;
            if (btnInstallManual != null) btnInstallManual.IsEnabled = false;
            if (btnUninstall != null) btnUninstall.IsEnabled = false;
        }

        private void BtnFolderCleanup_Click(object sender, RoutedEventArgs e)
        {
            // Reset all sensitive checkboxes to unchecked every time the dialog opens.
            var sensitiveCheckboxNames = new[]
            {
                ("ChkSensitive_amd_fidelityfx_dx12",  "amd_fidelityfx_dx12.dll"),
                ("ChkSensitive_amd_fidelityfx_fg_dx12", "amd_fidelityfx_framegeneration_dx12.dll"),
                ("ChkSensitive_amd_fidelityfx_vk",    "amd_fidelityfx_vk.dll"),
                ("ChkSensitive_dxgi",                  "dxgi.dll"),
                ("ChkSensitive_libxell",               "libxell.dll"),
                ("ChkSensitive_libxess",               "libxess.dll"),
                ("ChkSensitive_libxess_dx11",          "libxess_dx11.dll"),
                ("ChkSensitive_libxess_fg",            "libxess_fg.dll"),
            };
            foreach (var (name, _) in sensitiveCheckboxNames)
            {
                var chk = this.FindControl<CheckBox>(name);
                if (chk != null) chk.IsChecked = false;
            }
            var chkAll = this.FindControl<CheckBox>("ChkSensitiveSelectAll");
            if (chkAll != null) chkAll.IsChecked = false;

            var bdConfirm = this.FindControl<Grid>("BdConfirmFolderCleanup");
            if (bdConfirm != null) bdConfirm.IsVisible = true;

            var btnInstall = this.FindControl<Button>("BtnInstall");
            var btnInstallManual = this.FindControl<Button>("BtnInstallManual");
            var btnUninstall = this.FindControl<Button>("BtnUninstall");
            var btnCleanup = this.FindControl<Button>("BtnFolderCleanup");

            if (btnInstall != null) btnInstall.IsEnabled = false;
            if (btnInstallManual != null) btnInstallManual.IsEnabled = false;
            if (btnUninstall != null) btnUninstall.IsEnabled = false;
            if (btnCleanup != null) btnCleanup.IsEnabled = false;
        }

        private void ChkSensitiveSelectAll_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not CheckBox chkAll) return;
            bool check = chkAll.IsChecked == true;
            var names = new[]
            {
                "ChkSensitive_amd_fidelityfx_dx12",
                "ChkSensitive_amd_fidelityfx_fg_dx12",
                "ChkSensitive_amd_fidelityfx_vk",
                "ChkSensitive_dxgi",
                "ChkSensitive_libxell",
                "ChkSensitive_libxess",
                "ChkSensitive_libxess_dx11",
                "ChkSensitive_libxess_fg",
            };
            foreach (var name in names)
            {
                var chk = this.FindControl<CheckBox>(name);
                if (chk != null) chk.IsChecked = check;
            }
        }

        private void BtnConfirmFolderCleanupNo_Click(object sender, RoutedEventArgs e)
        {
            var bdConfirm = this.FindControl<Grid>("BdConfirmFolderCleanup");
            if (bdConfirm != null) bdConfirm.IsVisible = false;

            var btnInstall = this.FindControl<Button>("BtnInstall");
            var btnInstallManual = this.FindControl<Button>("BtnInstallManual");
            var btnUninstall = this.FindControl<Button>("BtnUninstall");
            var btnCleanup = this.FindControl<Button>("BtnFolderCleanup");

            if (btnInstall != null) btnInstall.IsEnabled = true;
            if (btnInstallManual != null) btnInstallManual.IsEnabled = true;
            if (btnUninstall != null) btnUninstall.IsEnabled = true;
            if (btnCleanup != null) btnCleanup.IsEnabled = true;

            // If we were shown from the corrupt-install flow, cancelling here cancels the install.
            if (_cleanupIsPreInstall)
            {
                _cleanupIsPreInstall = false;
                _preInstallCleanupSelectedFiles = null;
                _corruptInstallTcs?.TrySetResult("cancel");
                _corruptInstallTcs = null;
            }
        }

        private async void BtnConfirmFolderCleanupYes_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var bdConfirm = this.FindControl<Grid>("BdConfirmFolderCleanup");
                if (bdConfirm != null) bdConfirm.IsVisible = false;

                var btnInstall = this.FindControl<Button>("BtnInstall");
                var btnInstallManual = this.FindControl<Button>("BtnInstallManual");
                var btnUninstall = this.FindControl<Button>("BtnUninstall");
                var btnCleanup = this.FindControl<Button>("BtnFolderCleanup");

                if (btnInstall != null) btnInstall.IsEnabled = true;
                if (btnInstallManual != null) btnInstallManual.IsEnabled = true;
                if (btnUninstall != null) btnUninstall.IsEnabled = true;
                if (btnCleanup != null) btnCleanup.IsEnabled = true;

                // Collect which sensitive files the user opted to delete.
                var sensitiveMap = new[]
                {
                    ("ChkSensitive_amd_fidelityfx_dx12",    "amd_fidelityfx_dx12.dll"),
                    ("ChkSensitive_amd_fidelityfx_fg_dx12", "amd_fidelityfx_framegeneration_dx12.dll"),
                    ("ChkSensitive_amd_fidelityfx_vk",      "amd_fidelityfx_vk.dll"),
                    ("ChkSensitive_dxgi",                    "dxgi.dll"),
                    ("ChkSensitive_libxell",                 "libxell.dll"),
                    ("ChkSensitive_libxess",                 "libxess.dll"),
                    ("ChkSensitive_libxess_dx11",            "libxess_dx11.dll"),
                    ("ChkSensitive_libxess_fg",              "libxess_fg.dll"),
                };
                var selectedSensitive = sensitiveMap
                    .Where(pair => this.FindControl<CheckBox>(pair.Item1)?.IsChecked == true)
                    .Select(pair => pair.Item2)
                    .ToList();

                // If opened from the corrupt-install flow, store the selection and hand control
                // back to ExecuteInstallAsync — it will run the cleanup then the install.
                if (_cleanupIsPreInstall)
                {
                    _cleanupIsPreInstall = false;
                    _preInstallCleanupSelectedFiles = selectedSensitive;
                    _corruptInstallTcs?.TrySetResult("clean");
                    _corruptInstallTcs = null;
                    return;
                }

                try
                {
                    var installService = AppServices.Installations;
                    installService.ForceFolderCleanup(_game, selectedSensitive);

                    NeedsScan = true;
                    UpdateStatus();
                    LoadComponents();

                    var successMsg = GetResourceString("TxtFolderCleanupSuccess", "Folder cleanup completed.");
                    await ShowToastAsync(successMsg);
                }
                catch (Exception ex)
                {
                    var failFormat = GetResourceString("TxtFolderCleanupFail", "Folder cleanup failed: {0}");
                    var titleMsg = GetResourceString("TxtError", "Error");
                    await new ConfirmDialog(this, titleMsg, string.Format(failFormat, UserErrorFormatter.Describe(ex))).ShowDialog<object>(this);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnConfirmFolderCleanupYes_Click));
            }
        }
    }
}
