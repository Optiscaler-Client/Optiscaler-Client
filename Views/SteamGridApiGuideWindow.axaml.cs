using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using OptiscalerClient.Helpers;
using System.Diagnostics;

namespace OptiscalerClient.Views
{
    public partial class SteamGridApiGuideWindow : DialogWindowBase, IGamepadInputHost
    {
        GamepadHelperBase? IGamepadInputHost.GamepadHelper => DialogGamepadHelper;

        public SteamGridApiGuideWindow()
        {
            InitializeComponent();
            InitializeDialogBehavior();
        }

        public SteamGridApiGuideWindow(Window? owner)
        {
            InitializeComponent();
            InitializeDialogBehavior(owner);
            InitializeDialogPresentation(fitToScreen: true);

            DialogCenterHelper.PlaceInitial(this, owner, 600, 520);
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => SafeFireAndForget.Run(() => CloseAnimated(), context: nameof(BtnClose_Click));

        private Task CloseAnimated() => DialogChromeHelper.CloseAnimatedAsync(this);

        private void BtnOpenSteamGridPage_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "https://www.steamgriddb.com/profile/preferences/api",
                    UseShellExecute = true
                });
            }
            catch
            {
            }
        }
    }
}
