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

public partial class HelpView : UserControl
{
    public HelpView() => AvaloniaXamlLoader.Load(this);

    private MainWindow? Shell => this.VisualRoot as MainWindow;


}
