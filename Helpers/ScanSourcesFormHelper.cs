using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using OptiscalerClient.Models;
using OptiscalerClient.Views;

namespace OptiscalerClient.Helpers
{
    internal sealed class ScanSourcesFormHelper
    {
        private readonly Window _window;
        private readonly bool _normalizeFolders;
        private readonly string _logContext;

        public List<string> CustomFolders { get; } = new();

        public ScanSourcesFormHelper(Window window, bool normalizeFolders, string logContext)
        {
            _window = window;
            _normalizeFolders = normalizeFolders;
            _logContext = logContext;
        }

        public static void ApplySourceToggles(Window window, ScanSourcesConfig config)
        {
            var tglSteam = window.FindControl<ToggleSwitch>("TglSteam");
            var tglHeroic = window.FindControl<ToggleSwitch>("TglHeroic");
            var tglEpic = window.FindControl<ToggleSwitch>("TglEpic");
            var tglGOG = window.FindControl<ToggleSwitch>("TglGOG");
            var tglXbox = window.FindControl<ToggleSwitch>("TglXbox");
            var tglEA = window.FindControl<ToggleSwitch>("TglEA");
            var tglUbisoft = window.FindControl<ToggleSwitch>("TglUbisoft");
            var tglLutris = window.FindControl<ToggleSwitch>("TglLutris");
            var tglItch = window.FindControl<ToggleSwitch>("TglItch");

            if (tglSteam != null) tglSteam.IsChecked = config.ScanSteam;
            if (tglHeroic != null) tglHeroic.IsChecked = config.ScanHeroic;
            if (tglEpic != null) tglEpic.IsChecked = config.ScanEpic;
            if (tglGOG != null) tglGOG.IsChecked = config.ScanGOG;
            if (tglXbox != null) tglXbox.IsChecked = config.ScanXbox;
            if (tglEA != null) tglEA.IsChecked = config.ScanEA;
            if (tglUbisoft != null) tglUbisoft.IsChecked = config.ScanUbisoft;
            if (tglLutris != null) tglLutris.IsChecked = config.ScanLutris;
            if (tglItch != null) tglItch.IsChecked = config.ScanItch;
        }

        public static void ReadSourceToggles(Window window, ScanSourcesConfig config)
        {
            var tglSteam = window.FindControl<ToggleSwitch>("TglSteam");
            var tglHeroic = window.FindControl<ToggleSwitch>("TglHeroic");
            var tglEpic = window.FindControl<ToggleSwitch>("TglEpic");
            var tglGOG = window.FindControl<ToggleSwitch>("TglGOG");
            var tglXbox = window.FindControl<ToggleSwitch>("TglXbox");
            var tglEA = window.FindControl<ToggleSwitch>("TglEA");
            var tglUbisoft = window.FindControl<ToggleSwitch>("TglUbisoft");
            var tglLutris = window.FindControl<ToggleSwitch>("TglLutris");
            var tglItch = window.FindControl<ToggleSwitch>("TglItch");

            config.ScanSteam = tglSteam?.IsChecked ?? true;
            config.ScanHeroic = tglHeroic?.IsChecked ?? true;
            config.ScanEpic = tglEpic?.IsChecked ?? true;
            config.ScanGOG = tglGOG?.IsChecked ?? true;
            config.ScanXbox = tglXbox?.IsChecked ?? true;
            config.ScanEA = tglEA?.IsChecked ?? true;
            config.ScanUbisoft = tglUbisoft?.IsChecked ?? true;
            config.ScanLutris = tglLutris?.IsChecked ?? true;
            config.ScanItch = tglItch?.IsChecked ?? true;
        }

        public static void SetFilterMode(Window window, UpscalerFilterMode mode)
        {
            var rb1 = window.FindControl<RadioButton>("RbFilterShowAll");
            var rb2 = window.FindControl<RadioButton>("RbFilterHideWithoutUpscaler");
            var rb3 = window.FindControl<RadioButton>("RbFilterSkipWithoutUpscaler");
            if (rb1 == null || rb2 == null || rb3 == null) return;
            rb1.IsChecked = mode == UpscalerFilterMode.ShowAll;
            rb2.IsChecked = mode == UpscalerFilterMode.HideWithoutUpscaler;
            rb3.IsChecked = mode == UpscalerFilterMode.SkipWithoutUpscaler;
        }

        public static UpscalerFilterMode GetSelectedFilterMode(Window window)
        {
            if (window.FindControl<RadioButton>("RbFilterHideWithoutUpscaler")?.IsChecked == true)
                return UpscalerFilterMode.HideWithoutUpscaler;
            if (window.FindControl<RadioButton>("RbFilterSkipWithoutUpscaler")?.IsChecked == true)
                return UpscalerFilterMode.SkipWithoutUpscaler;
            return UpscalerFilterMode.ShowAll;
        }

        public void LoadCustomFolders(IEnumerable<string> folders)
        {
            CustomFolders.Clear();
            CustomFolders.AddRange(folders);
            RefreshCustomFoldersList();
        }

        public void RefreshCustomFoldersList()
        {
            var pnlCustomFolders = _window.FindControl<StackPanel>("PnlCustomFolders");
            var txtNoCustomFolders = _window.FindControl<TextBlock>("TxtNoCustomFolders");
            if (pnlCustomFolders == null) return;

            pnlCustomFolders.Children.Clear();

            if (CustomFolders.Count == 0)
            {
                if (txtNoCustomFolders != null)
                    pnlCustomFolders.Children.Add(txtNoCustomFolders);
                return;
            }

            foreach (var folder in CustomFolders)
                pnlCustomFolders.Children.Add(CreateFolderCard(folder));
        }

        private Border CreateFolderCard(string folderPath)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*, Auto") };

            var txtPath = new TextBlock
            {
                Text = folderPath,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Foreground = Application.Current?.FindResource("BrTextPrimary") as IBrush ?? Brushes.White,
                TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 12, 0)
            };

            var btnRemove = new Button
            {
                Content = Application.Current?.FindResource("TxtRemove") as string ?? "Remove",
                Classes = { "BtnSecondary" },
                Padding = new Thickness(12, 4),
                FontSize = 11,
                Tag = folderPath
            };
            btnRemove.Click += BtnRemoveFolder_Click;

            grid.Children.Add(txtPath);
            Grid.SetColumn(txtPath, 0);
            grid.Children.Add(btnRemove);
            Grid.SetColumn(btnRemove, 1);

            return new Border
            {
                Background = Application.Current?.FindResource("BrBgSurface") as IBrush ?? Brushes.Transparent,
                BorderBrush = Application.Current?.FindResource("BrBorderSubtle") as IBrush ?? Brushes.DimGray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 8),
                Child = grid
            };
        }

        public async void BtnAddFolder_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var folders = await _window.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                    {
                        Title = "Select Game Folder",
                        AllowMultiple = false
                    });

                    if (folders != null && folders.Count > 0)
                    {
                        var selectedPath = folders[0].Path.IsAbsoluteUri
                            ? folders[0].Path.LocalPath
                            : folders[0].TryGetLocalPath();

                        if (string.IsNullOrEmpty(selectedPath) || !Directory.Exists(selectedPath))
                            return;

                        if (_normalizeFolders)
                        {
                            // Folder URIs can carry a trailing separator, so "Games" and "Games/" would
                            // otherwise both be added and scanned twice.
                            selectedPath = NormalizeFolderPath(selectedPath);
                        }

                        var alreadyAdded = _normalizeFolders
                            ? CustomFolders.Any(f => NormalizeFolderPath(f) == selectedPath)
                            : CustomFolders.Contains(selectedPath);

                        if (!alreadyAdded)
                        {
                            CustomFolders.Add(selectedPath);
                            RefreshCustomFoldersList();
                        }
                    }
                }
                catch (Exception ex) { DebugWindow.Log($"[{_logContext}] Add folder failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnAddFolder_Click));
            }
        }

        private static string NormalizeFolderPath(string path) =>
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

        public void BtnRemoveFolder_Click(object? sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string folderPath)
            {
                CustomFolders.Remove(folderPath);
                RefreshCustomFoldersList();
            }
        }
    }
}
