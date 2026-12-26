// Phase 3 presentation split: MainWindow shell member group.
using Avalonia;
using Avalonia.Controls;


namespace OptiscalerClient.Views
{
    public partial class MainWindow
    {
        private void MainWindow_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            // Only save state for relevant properties
            if (e.Property == Window.WindowStateProperty ||
                e.Property == Window.WidthProperty ||
                e.Property == Window.HeightProperty)
            {
                SaveWindowState();
            }
        }

        private void RestoreWindowState()
        {
            var config = _componentService.Config;

            // Restore window size
            if (config.WindowWidth > 0 && config.WindowHeight > 0)
            {
                this.Width = config.WindowWidth;
                this.Height = config.WindowHeight;
            }

            // Restore window position (only if valid)
            if (!double.IsNaN(config.WindowLeft) && !double.IsNaN(config.WindowTop) &&
                config.WindowLeft >= 0 && config.WindowTop >= 0)
            {
                this.Position = new PixelPoint((int)config.WindowLeft, (int)config.WindowTop);
            }

            // Restore maximized state
            if (config.WindowMaximized)
            {
                this.WindowState = WindowState.Maximized;
            }
        }

        private void SaveWindowState()
        {
            if (_suppressConfigSaveOnClose) return;
            try
            {
                var config = _componentService.Config;

                // Save window size (only when not maximized)
                if (this.WindowState != WindowState.Maximized)
                {
                    if (this.Width > 0 && this.Height > 0)
                    {
                        config.WindowWidth = this.Width;
                        config.WindowHeight = this.Height;
                    }
                }

                // Save window position
                var position = this.Position;
                if (!double.IsNaN(position.X) && !double.IsNaN(position.Y))
                {
                    config.WindowLeft = position.X;
                    config.WindowTop = position.Y;
                }

                // Save maximized state
                config.WindowMaximized = this.WindowState == WindowState.Maximized;

                // Save configuration
                _componentService.SaveConfiguration();
            }
            catch
            {
                // Ignore errors during window state saving
            }
        }

        private string GetResourceString(string key, string fallback)
        {
            return Application.Current?.TryFindResource(key, out var res) == true && res is string str ? str : fallback;
        }
    }
}
