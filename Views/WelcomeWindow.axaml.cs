// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using System.Diagnostics;
using OptiscalerClient.Helpers;

namespace OptiscalerClient.Views
{
    public partial class WelcomeWindow : Window
    {
        public WelcomeWindow()
        {
            InitializeComponent();
            DialogDimHelper.Register(this);
        }

        public WelcomeWindow(Window owner)
        {
            InitializeComponent();
            DialogDimHelper.Register(this);
            WindowScreenFitHelper.FitToScreen(this);

            // Flicker-free startup: start invisible, show after positioning
            this.Opacity = 0;
            DialogCenterHelper.Register(this, owner);

            DialogChromeHelper.AttachTitleBarDrag(this);

            var versionLabel = this.FindControl<TextBlock>("TxtVersionDisplay");
            if (versionLabel != null)
                versionLabel.Text = $"v{App.AppVersion}";

            // Renders TxtWelcomeWhatsNew1, 2, 3... until a key is missing, so a release's changelog
            // can have as many or as few bullets as it actually needs - see the comment in the .axaml.
            var whatsNewList = this.FindControl<StackPanel>("WhatsNewList");
            if (whatsNewList != null)
            {
                for (int i = 1; ; i++)
                {
                    var entry = GetResourceString($"TxtWelcomeWhatsNew{i}", string.Empty);
                    if (string.IsNullOrEmpty(entry)) break;

                    whatsNewList.Children.Add(new TextBlock
                    {
                        Text = entry,
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 12,
                        Foreground = this.FindResource("BrTextPrimary") as IBrush,
                        LineHeight = 17
                    });
                }
            }

            DialogChromeHelper.AttachFadeIn(this);
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => SafeFireAndForget.Run(() => CloseAnimated(), context: nameof(BtnClose_Click));

        private void BtnOpenChangelog_Click(object sender, RoutedEventArgs e)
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
        }

        private Task CloseAnimated() => DialogChromeHelper.CloseAnimatedAsync(this);

        private string GetResourceString(string key, string fallback)
        {
            return Application.Current?.TryFindResource(key, out var res) == true && res is string str ? str : fallback;
        }
    }
}
