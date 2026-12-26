using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using System;
using System.Diagnostics;
using System.Threading.Tasks;
using OptiscalerClient.Helpers;

namespace OptiscalerClient.Views
{
    public partial class UpdateAvailableWindow : Window
    {
        public UpdateAvailableWindow()
        {
            InitializeComponent();
            DialogDimHelper.Register(this);
        }

        public UpdateAvailableWindow(Window owner, string latestVersion)
        {
            InitializeComponent();
            DialogDimHelper.Register(this);

            // Flicker-free startup: start invisible, show after positioning
            this.Opacity = 0;

            DialogCenterHelper.PlaceInitial(this, owner, 460, 260);
            DialogChromeHelper.AttachTitleBarDrag(this);

            var messageText = this.FindControl<TextBlock>("TxtUpdateMessage");
            if (messageText != null)
            {
                var format = GetResourceString("TxtUpdateAvailablePopupMessage",
                    "A new version of OptiScaler Client is available: v{0}. You're currently using v{1}.");
                messageText.Text = string.Format(format, latestVersion, App.AppVersion);
            }

            DialogChromeHelper.AttachFadeIn(this);
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private void BtnLater_Click(object sender, RoutedEventArgs e) => SafeFireAndForget.Run(() => CloseAnimated(), context: nameof(BtnLater_Click));

        private void BtnViewOnGithub_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "https://github.com/Optiscaler-Client/Optiscaler-Client/releases",
                    UseShellExecute = true
                });
            }
            catch { }

            SafeFireAndForget.Run(() => CloseAnimated(), context: nameof(BtnViewOnGithub_Click));
        }

        private Task CloseAnimated() => DialogChromeHelper.CloseAnimatedAsync(this);

        private string GetResourceString(string key, string fallback)
        {
            return Application.Current?.TryFindResource(key, out var res) == true && res is string str ? str : fallback;
        }
    }
}
