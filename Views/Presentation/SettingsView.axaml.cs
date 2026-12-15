// Generated presentation view for the MainWindow shell. Event handlers keep their original
// names/signatures and forward to the shell, so gamepad navigation and focus order are unchanged.
using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;

namespace OptiscalerClient.Views.Presentation;

public partial class SettingsView : UserControl
{
    public SettingsView() => AvaloniaXamlLoader.Load(this);

    private MainWindow? Shell => this.VisualRoot as MainWindow;

        private void BtnClearAppCache_Click(object sender, RoutedEventArgs e) => Shell?.BtnClearAppCache_Click(sender, e);
        private void BtnContextHelp_Click(object? sender, RoutedEventArgs e) => Shell?.BtnContextHelp_Click(sender, e);
        private void BtnManageCache_Click(object sender, RoutedEventArgs e) => Shell?.BtnManageCache_Click(sender, e);
        private void BtnManageDefaultVersions_Click(object sender, RoutedEventArgs e) => Shell?.BtnManageDefaultVersions_Click(sender, e);
        private void BtnManageProxy_Click(object sender, RoutedEventArgs e) => Shell?.BtnManageProxy_Click(sender, e);
        private void BtnManageScanSources_Click(object sender, RoutedEventArgs e) => Shell?.BtnManageScanSources_Click(sender, e);
        private void BtnOpenAppCacheFolder_Click(object sender, RoutedEventArgs e) => Shell?.BtnOpenAppCacheFolder_Click(sender, e);
        private void BtnSaveSteamGridApiKey_Click(object sender, RoutedEventArgs e) => Shell?.BtnSaveSteamGridApiKey_Click(sender, e);
        private void BtnSteamGridApiGuide_Click(object sender, RoutedEventArgs e) => Shell?.BtnSteamGridApiGuide_Click(sender, e);
        private void CmbDefaultGpu_SelectionChanged(object sender, SelectionChangedEventArgs e) => Shell?.CmbDefaultGpu_SelectionChanged(sender, e);
        private void CmbLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e) => Shell?.CmbLanguage_SelectionChanged(sender, e);
        private void CmbRenderingMode_SelectionChanged(object? sender, SelectionChangedEventArgs e) => Shell?.CmbRenderingMode_SelectionChanged(sender, e);
        private void SettingsBackground_PointerPressed(object? sender, PointerPressedEventArgs e) => Shell?.SettingsBackground_PointerPressed(sender, e);
        private void SettingsWrap_SizeChanged(object? sender, SizeChangedEventArgs e) => Shell?.SettingsWrap_SizeChanged(sender, e);
        private void TglAnimations_IsCheckedChanged(object sender, RoutedEventArgs e) => Shell?.TglAnimations_IsCheckedChanged(sender, e);
        private void TglExperimentalFeatures_IsCheckedChanged(object sender, RoutedEventArgs e) => Shell?.TglExperimentalFeatures_IsCheckedChanged(sender, e);
        private void TxtSteamGridApiKey_LostFocus(object sender, RoutedEventArgs e) => Shell?.TxtSteamGridApiKey_LostFocus(sender, e);
}
