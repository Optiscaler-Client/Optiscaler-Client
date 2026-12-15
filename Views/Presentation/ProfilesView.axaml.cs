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

public partial class ProfilesView : UserControl
{
    public ProfilesView() => AvaloniaXamlLoader.Load(this);

    private MainWindow? Shell => this.VisualRoot as MainWindow;

        private void BtnContextHelp_Click(object? sender, RoutedEventArgs e) => Shell?.BtnContextHelp_Click(sender, e);
        private void BtnDeleteProfileView_Click(object? sender, RoutedEventArgs e) => Shell?.BtnDeleteProfileView_Click(sender, e);
        private void BtnDuplicateProfileView_Click(object? sender, RoutedEventArgs e) => Shell?.BtnDuplicateProfileView_Click(sender, e);
        private void BtnEditProfileView_Click(object? sender, RoutedEventArgs e) => Shell?.BtnEditProfileView_Click(sender, e);
        private void BtnExportProfileView_Click(object? sender, RoutedEventArgs e) => Shell?.BtnExportProfileView_Click(sender, e);
        private void BtnImportProfileView_Click(object? sender, RoutedEventArgs e) => Shell?.BtnImportProfileView_Click(sender, e);
        private void BtnNewProfileView_Click(object? sender, RoutedEventArgs e) => Shell?.BtnNewProfileView_Click(sender, e);
        private void BtnSetDefaultView_Click(object? sender, RoutedEventArgs e) => Shell?.BtnSetDefaultView_Click(sender, e);
        private void TxtProfileSearchView_TextChanged(object? sender, TextChangedEventArgs e) => Shell?.TxtProfileSearchView_TextChanged(sender, e);
}
