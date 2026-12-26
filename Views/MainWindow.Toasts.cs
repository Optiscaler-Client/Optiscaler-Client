// Phase 3 presentation split: MainWindow shell member group.
using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using System.Collections.ObjectModel;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using System.IO;
using System.Collections.Generic;
using System.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Avalonia.VisualTree;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models.Help;
using OptiscalerClient.Views.Presentation;
using Avalonia.Styling;
using System.Text.Json;
using System.Globalization;
using System.Reflection;


namespace OptiscalerClient.Views
{
    public partial class MainWindow
    {
        private void ShowToast(string message, bool showProgress = false, double? progressPercent = null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                var txtToastMessage = _txtToastMessage ?? this.FindControl<TextBlock>("TxtToastMessage");
                var bdToast = _bdToast ?? this.FindControl<Border>("BdToast");
                var prgToast = _prgToast ?? this.FindControl<ProgressBar>("PrgToast");
                var txtToastIcon = _txtToastIcon ?? this.FindControl<TextBlock>("TxtToastIcon");

                if (txtToastMessage != null) txtToastMessage.Text = message;
                if (txtToastIcon != null && showProgress) txtToastIcon.Text = "...";
                if (bdToast != null) bdToast.IsVisible = true;
                if (prgToast != null)
                {
                    prgToast.IsVisible = showProgress;
                    prgToast.IsIndeterminate = !progressPercent.HasValue;
                    if (progressPercent.HasValue) prgToast.Value = progressPercent.Value;
                }
            });
        }

        private void UpdateToastProgress(string message, double progressPercent)
        {
            ShowToast(message, showProgress: true, progressPercent: progressPercent);
        }

        private void HideToast()
        {
            Dispatcher.UIThread.Post(() =>
            {
                var bdToast = _bdToast ?? this.FindControl<Border>("BdToast");
                var prgToast = _prgToast ?? this.FindControl<ProgressBar>("PrgToast");

                if (bdToast != null) bdToast.IsVisible = false;
                if (prgToast != null) prgToast.IsVisible = false;
            });
        }

        private async Task HideToastAfterAsync(int delayMs)
        {
            await Task.Delay(delayMs);
            HideToast();
        }

        private void ShowSecondaryToast(string message)
        {
            Dispatcher.UIThread.Post(() =>
            {
                var txtToast = _txtToastSecondaryMessage ?? this.FindControl<TextBlock>("TxtToastSecondaryMessage");
                var bdToast = _bdToastSecondary ?? this.FindControl<Border>("BdToastSecondary");

                if (txtToast != null) txtToast.Text = message;
                if (bdToast != null) bdToast.IsVisible = true;
            });

            SafeFireAndForget.Run(() => HideSecondaryToastAfterAsync(1500), context: nameof(ShowSecondaryToast));
        }

        private async Task HideSecondaryToastAfterAsync(int delayMs)
        {
            await Task.Delay(delayMs);
            Dispatcher.UIThread.Post(() =>
            {
                var bdToast = _bdToastSecondary ?? this.FindControl<Border>("BdToastSecondary");
                if (bdToast != null) bdToast.IsVisible = false;
            });
        }
    }
}
