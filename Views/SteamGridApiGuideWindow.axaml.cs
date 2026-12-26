using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using OptiscalerClient.Helpers;
using System;
using System.Diagnostics;
using System.Threading.Tasks;

namespace OptiscalerClient.Views
{
    public partial class SteamGridApiGuideWindow : DialogWindowBase, IGamepadInputHost
    {
        private GamepadDialogNavigationHelper? _gamepadHelper;

        GamepadHelperBase? IGamepadInputHost.GamepadHelper => _gamepadHelper;

        public SteamGridApiGuideWindow()
        {
            InitializeComponent();
            InitializeDialogBehavior();
        }

        public SteamGridApiGuideWindow(Window? owner)
        {
            InitializeComponent();
            InitializeDialogBehavior(owner);
            WindowScreenFitHelper.FitToScreen(this);

            Opacity = 0;

            DialogCenterHelper.PlaceInitial(this, owner, 600, 520);
            DialogChromeHelper.AttachTitleBarDrag(this);

            Opened += (s, e) =>
            {
                DialogChromeHelper.ApplyFadeIn(this);

                if (_gamepadHelper == null)
                {
                    _gamepadHelper = new GamepadDialogNavigationHelper(this, this.FindControl<ScrollViewer>("MainScrollViewer"));
                }

            };

            Closed += (s, e) =>
            {
                _gamepadHelper?.Dispose();
                _gamepadHelper = null;
            };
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
