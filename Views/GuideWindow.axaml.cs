using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using System;
using System.Threading.Tasks;
using OptiscalerClient.Helpers;

namespace OptiscalerClient.Views
{
    public partial class GuideWindow : Window
    {
        public GuideWindow()
        {
            InitializeComponent();
            DialogDimHelper.Register(this);
        }

        public GuideWindow(Window? owner)
        {
            InitializeComponent();
            DialogDimHelper.Register(this);
            WindowScreenFitHelper.FitToScreen(this);

            // 100% Flicker-free startup strategy:
            this.Opacity = 0;

            DialogCenterHelper.PlaceInitial(this, owner, 550, 620);
            DialogChromeHelper.AttachTitleBarDrag(this);
            DialogChromeHelper.AttachFadeIn(this);
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => SafeFireAndForget.Run(() => CloseAnimated(), context: nameof(BtnClose_Click));

        private Task CloseAnimated() => DialogChromeHelper.CloseAnimatedAsync(this);
    }
}
