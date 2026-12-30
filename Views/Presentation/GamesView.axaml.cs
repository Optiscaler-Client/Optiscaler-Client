// Generated presentation view for the MainWindow shell. Event handlers keep their original
// names/signatures and forward to the shell, so gamepad navigation and focus order are unchanged.
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace OptiscalerClient.Views.Presentation;

public partial class GamesView : UserControl
{
    public GamesView() => AvaloniaXamlLoader.Load(this);

    private MainWindow? Shell => this.VisualRoot as MainWindow;

    private void BtnAddManual_Click(object sender, RoutedEventArgs e) => Shell?.BtnAddManual_Click(sender, e);
    private void BtnBulkInstall_Click(object sender, RoutedEventArgs e) => Shell?.BtnBulkInstall_Click(sender, e);
    private void BtnContextHelp_Click(object? sender, RoutedEventArgs e) => Shell?.BtnContextHelp_Click(sender, e);
    private void BtnEditModeDone_Click(object? sender, RoutedEventArgs e) => Shell?.BtnEditModeDone_Click(sender, e);
    private void BtnEditMode_Click(object? sender, RoutedEventArgs e) => Shell?.BtnEditMode_Click(sender, e);
    private void BtnFastInstall_Click(object? sender, RoutedEventArgs e) => Shell?.BtnFastInstall_Click(sender, e);
    private void BtnFastInstall_Loaded(object? sender, RoutedEventArgs e) => Shell?.BtnFastInstall_Loaded(sender, e);
    private void BtnManage_Click(object sender, RoutedEventArgs e) => Shell?.BtnManage_Click(sender, e);
    private void BtnMoveDown_Click(object? sender, RoutedEventArgs e) => Shell?.BtnMoveDown_Click(sender, e);
    private void BtnMoveUp_Click(object? sender, RoutedEventArgs e) => Shell?.BtnMoveUp_Click(sender, e);
    private void BtnRemoveGame_Click(object sender, RoutedEventArgs e) => Shell?.BtnRemoveGame_Click(sender, e);
    private void BtnScan_Click(object sender, RoutedEventArgs e) => Shell?.BtnScan_Click(sender, e);
    private void BtnToggleFavorite_Click(object? sender, RoutedEventArgs e) => Shell?.BtnToggleFavorite_Click(sender, e);
    private void BtnToggleFavorite_Loaded(object? sender, RoutedEventArgs e) => Shell?.BtnToggleFavorite_Loaded(sender, e);
    private void BtnToggleHide_Click(object? sender, RoutedEventArgs e) => Shell?.BtnToggleHide_Click(sender, e);
    private void BtnViewGrid_Click(object sender, RoutedEventArgs e) => Shell?.BtnViewGrid_Click(sender, e);
    private void BtnViewList_Click(object sender, RoutedEventArgs e) => Shell?.BtnViewList_Click(sender, e);
    private void ChkFilters_IsCheckedChanged(object? sender, RoutedEventArgs e) => Shell?.ChkFilters_IsCheckedChanged(sender, e);
    private void AdvancedFilter_SelectionChanged(object? sender, SelectionChangedEventArgs e) => Shell?.AdvancedFilter_SelectionChanged(sender, e);
    private void BtnResetFilters_Click(object? sender, RoutedEventArgs e) => Shell?.BtnResetFilters_Click(sender, e);
    private void FiltersFlyout_Opened(object? sender, EventArgs e) => Shell?.RefreshAdvancedFilters();
    private void DragHandle_PointerPressed(object? sender, PointerPressedEventArgs e) => Shell?.DragHandle_PointerPressed(sender, e);
    private void GameGridCard_PointerEntered(object? sender, PointerEventArgs e) => Shell?.GameGridCard_PointerEntered(sender, e);
    private void GameGridCard_PointerExited(object? sender, PointerEventArgs e) => Shell?.GameGridCard_PointerExited(sender, e);
    private void GameGridCard_Tapped(object? sender, TappedEventArgs e) => Shell?.GameGridCard_Tapped(sender, e);
    private void GameListScrollViewer_PointerWheelChanged(object sender, PointerWheelEventArgs e) => Shell?.GameListScrollViewer_PointerWheelChanged(sender, e);
    private void TxtSearch_GotFocus(object sender, GotFocusEventArgs e) => Shell?.TxtSearch_GotFocus(sender, e);
    private void TxtSearch_LostFocus(object sender, RoutedEventArgs e) => Shell?.TxtSearch_LostFocus(sender, e);
    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e) => Shell?.TxtSearch_TextChanged(sender, e);
}
