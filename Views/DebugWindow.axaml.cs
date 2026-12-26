using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using OptiscalerClient.Services;
using System;
using System.Collections.Generic;
using System.Text;

using OptiscalerClient.Helpers;

namespace OptiscalerClient.Views
{
    /// <summary>
    /// In-app log viewer. It is a consumer/sink of <see cref="AppLogger.Shared"/> rather than a
    /// logging hub: entries already pass through masking, debug output and the rotating file. The
    /// static <see cref="Log(string)"/> overloads are kept as thin legacy adapters forwarding to
    /// the unified logger.
    /// </summary>
    public partial class DebugWindow : Window, ILogSink
    {
        private const int MaxLogLines = 2000;
        private readonly StringBuilder _logContent = new StringBuilder();
        private readonly Queue<int> _lineLengths = new Queue<int>();
        private static DebugWindow? _instance;
        public static DebugWindow? Instance => _instance;
        public static bool IsLoggingEnabled => _instance != null;

        /// <summary>Session-only testing aid: lets the Manage window be resized like a normal
        /// window (see ManageGameWindow.Responsive.cs). Off by default; applies to windows opened
        /// after it's checked.</summary>
        public static bool MakeManageWindowResizable { get; private set; }

        public DebugWindow()
        {
            InitializeComponent();
            _instance = this;

            this.Closed += (s, e) =>
            {
                AppLogger.Shared.RemoveSink(this);
                if (ReferenceEquals(_instance, this)) _instance = null;
            };

            AppLogger.Shared.AddSink(this);
            Log("Debug Window Initialized");
        }

        public DebugWindow(bool isStartup) : this()
        {
        }

        private void InitializeComponent()
        {
            AvaloniaXamlLoader.Load(this);
        }

        /// <summary>Legacy adapter; forwards to the unified logger.</summary>
        public static void Log(string message) => AppLogger.Shared.Info(message);

        /// <summary>Legacy lazy adapter; forwards to the unified logger.</summary>
        public static void Log(Func<string> messageFactory) =>
            AppLogger.Shared.Log(LogLevel.Info, messageFactory);

        public void Write(LogEntry entry)
        {
            Dispatcher.UIThread.Post(() =>
            {
                // The window may have closed (or been replaced) before this queued callback ran.
                if (!ReferenceEquals(_instance, this)) return;
                AppendLine(entry.FormatCompact());
            });
        }

        private void AppendLine(string line)
        {
            var txtLogs = this.FindControl<SelectableTextBlock>("TxtLogs");
            var scroll = this.FindControl<ScrollViewer>("LogScrollViewer");
            if (txtLogs == null) return;

            var formatted = line + Environment.NewLine;
            _logContent.Append(formatted);
            _lineLengths.Enqueue(formatted.Length);

            while (_lineLengths.Count > MaxLogLines)
            {
                var trimLength = _lineLengths.Dequeue();
                if (_logContent.Length >= trimLength)
                {
                    _logContent.Remove(0, trimLength);
                }
                else
                {
                    _logContent.Clear();
                    _lineLengths.Clear();
                    break;
                }
            }

            txtLogs.Text = _logContent.ToString();

            if (scroll != null) scroll.ScrollToEnd();
        }

        private void ChkManageResizable_Changed(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            MakeManageWindowResizable = (sender as CheckBox)?.IsChecked == true;
        }

        private void BtnClear_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            _logContent.Clear();
            _lineLengths.Clear();
            var txtLogs = this.FindControl<SelectableTextBlock>("TxtLogs");
            if (txtLogs != null) txtLogs.Text = "";
        }

        private async void BtnCopy_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var topLevel = TopLevel.GetTopLevel(this);
                    if (topLevel?.Clipboard != null)
                        await topLevel.Clipboard.SetTextAsync(_logContent.ToString());
                }
                catch (Exception ex)
                {
                    AppLogger.Shared.Warn($"Clipboard copy failed: {ex.Message}", "DebugWindow");
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnCopy_Click));
            }
        }

        private void BtnOpenCacheFolder_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            try
            {
                PlatformServiceFactory.CreateShellService().OpenFolder(OptiscalerClient.Services.AppPaths.GetAppDataRoot());
            }
            catch (Exception ex)
            {
                Log(() => $"[DebugWindow] Failed to open cache folder: {ex.Message}");
            }
        }
    }
}
