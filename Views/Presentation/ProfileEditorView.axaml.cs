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

public partial class ProfileEditorView : UserControl
{
    public ProfileEditorView() => AvaloniaXamlLoader.Load(this);

    private MainWindow? Shell => this.VisualRoot as MainWindow;

        private void BtnAdvancedModeEd_Click(object? sender, RoutedEventArgs e) => Shell?.BtnAdvancedModeEd_Click(sender, e);
        private void BtnEasyModeEd_Click(object? sender, RoutedEventArgs e) => Shell?.BtnEasyModeEd_Click(sender, e);
        private void BtnEditorBack_Click(object? sender, RoutedEventArgs e) => Shell?.BtnEditorBack_Click(sender, e);
        private void BtnEditorSave_Click(object? sender, RoutedEventArgs e) => Shell?.BtnEditorSave_Click(sender, e);
        private void TxtSettingsSearchEd_TextChanged(object? sender, TextChangedEventArgs e) => Shell?.TxtSettingsSearchEd_TextChanged(sender, e);
}
