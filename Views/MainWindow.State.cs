// Phase 3 presentation split: MainWindow shell member group.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace OptiscalerClient.Views
{
    public partial class MainWindow
    {
        private DispatcherTimer? _windowStateSaveTimer;

        private void MainWindow_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            // Only save state for relevant properties
            if (e.Property == Window.WindowStateProperty ||
                e.Property == Window.WidthProperty ||
                e.Property == Window.HeightProperty)
            {
                ScheduleWindowStateSave();
            }
        }

        /// <summary>
        /// Moving or resizing raises these events many times per second: keep the config object
        /// current on each one, but write it to disk only once the window has settled.
        /// </summary>
        private void ScheduleWindowStateSave()
        {
            CaptureWindowState();
            if (_windowStateSaveTimer == null)
            {
                _windowStateSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                _windowStateSaveTimer.Tick += (_, _) => SaveWindowState();
            }
            _windowStateSaveTimer.Stop();
            _windowStateSaveTimer.Start();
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
            _windowStateSaveTimer?.Stop();
            if (_suppressConfigSaveOnClose) return;
            CaptureWindowState();
            _componentService.SaveConfiguration();
        }

        private void CaptureWindowState()
        {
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
            }
            catch
            {
                // Ignore errors while reading the window state
            }
        }

        private string GetResourceString(string key, string fallback)
        {
            return Application.Current?.TryFindResource(key, out var res) == true && res is string str ? str : fallback;
        }
    }
}
