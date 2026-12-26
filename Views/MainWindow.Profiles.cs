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
        private OptiScalerProfile? _selectedProfileView;

        private string _profileSearchTextView = string.Empty;

        private ProfileManagementService _profileService => _viewServices.Profiles;

        public bool IsProfileEditorOpen { get; private set; }

        private void LoadProfilesView(bool forceRefresh = true)
        {
            var pnl = this.FindControl<StackPanel>("PnlProfilesView");
            if (pnl == null) return;
            pnl.Children.Clear();

            var defaultName = _componentService.Config.DefaultProfileName;
            if (string.IsNullOrWhiteSpace(defaultName))
                defaultName = OptiScalerProfile.BuiltInDefaultName;

            var allProfiles = _profileService.GetAllProfiles(forceRefresh);
            var customCount = allProfiles.Count(p => !p.IsBuiltIn);

            var filtered = allProfiles.Where(p =>
                string.IsNullOrWhiteSpace(_profileSearchTextView)
                || p.Name.Contains(_profileSearchTextView, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(p.Description) && p.Description.Contains(_profileSearchTextView, StringComparison.OrdinalIgnoreCase))
            ).ToList();

            var txtInfo = this.FindControl<TextBlock>("TxtProfileInfoView");
            if (txtInfo != null)
            {
                txtInfo.Text = string.IsNullOrWhiteSpace(_profileSearchTextView)
                    ? string.Format(GetResourceString("TxtProfInfoFormat", "{0} profile(s) ({1} custom)."), allProfiles.Count, customCount)
                    : string.Format(GetResourceString("TxtProfSearchResultFormat", "{0} result(s) of {1}."), filtered.Count, allProfiles.Count);
            }

            if (!filtered.Any())
            {
                pnl.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(_profileSearchTextView) ? GetResourceString("TxtProfNotFound", "No profiles found.") : GetResourceString("TxtProfSearchNotFound", "No matching profiles found."),
                    Foreground = Brushes.Gray,
                    FontSize = 11,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                    Margin = new Thickness(0, 10)
                });
                _selectedProfileView = null;
            }
            else
            {
                foreach (var profile in filtered)
                    pnl.Children.Add(CreateProfileCardView(profile, defaultName));
            }

            // Restore selection
            if (_selectedProfileView != null)
                _selectedProfileView = filtered.FirstOrDefault(p => p.Name.Equals(_selectedProfileView.Name, StringComparison.OrdinalIgnoreCase));

            UpdateProfileViewButtons(defaultName);
            HighlightProfileCardView();
        }

        private Border CreateProfileCardView(OptiScalerProfile profile, string defaultName)
        {
            var titleRow = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6 };
            titleRow.Children.Add(new TextBlock
            {
                Text = profile.Name,
                FontWeight = FontWeight.Bold,
                Foreground = Application.Current?.FindResource("BrTextPrimary") as IBrush ?? Brushes.White
            });

            if (profile.Name.Equals(defaultName, StringComparison.OrdinalIgnoreCase))
            {
                titleRow.Children.Add(new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(0x25, 0x8B, 0x73, 0xF8)),
                    BorderBrush = Application.Current?.FindResource("BrAccent") as IBrush ?? Brushes.DimGray,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(8, 2),
                    Child = new TextBlock
                    {
                        Text = GetResourceString("TxtDefaultBadge", "Default"),
                        FontSize = 10,
                        FontWeight = FontWeight.Bold,
                        Foreground = Application.Current?.FindResource("BrAccent") as IBrush ?? Brushes.Gray
                    }
                });
            }

            var stack = new StackPanel { VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
            stack.Children.Add(titleRow);
            if (!string.IsNullOrWhiteSpace(profile.Description))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = profile.Description,
                    FontSize = 10,
                    Foreground = Application.Current?.FindResource("BrTextSecondary") as IBrush ?? Brushes.Gray,
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0)
                });
            }

            var border = new Border
            {
                Background = Application.Current?.FindResource("BrBgCard") as IBrush ?? Brushes.Transparent,
                BorderBrush = Application.Current?.FindResource("BrBorderSubtle") as IBrush ?? Brushes.DimGray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(16, 12),
                Child = stack,
                Tag = profile,
                Cursor = new Cursor(StandardCursorType.Hand),
                Focusable = true,
                BoxShadow = BoxShadows.Parse("0 2 8 -2 #30000000")
            };
            border.Classes.Add("Card");
            border.Classes.Add("Interactive");

            void SelectCard(object? s)
            {
                if (s is Border b && b.Tag is OptiScalerProfile p)
                {
                    _selectedProfileView = p;
                    var def = _componentService.Config.DefaultProfileName ?? OptiScalerProfile.BuiltInDefaultName;
                    UpdateProfileViewButtons(def);
                    HighlightProfileCardView();
                }
            }

            border.PointerPressed += (s, e) => SelectCard(s);
            border.KeyUp += (s, e) =>
            {
                if (e.Key == Key.Enter)
                    SelectCard(s);
            };
            border.GotFocus += (s, e) =>
            {
                if (s is Border b)
                    b.BorderBrush = Application.Current?.FindResource("BrAccent") as IBrush ?? Brushes.White;
            };
            border.LostFocus += (s, e) => HighlightProfileCardView();

            return border;
        }

        private void HighlightProfileCardView()
        {
            var pnl = this.FindControl<StackPanel>("PnlProfilesView");
            if (pnl == null) return;
            foreach (var child in pnl.Children)
            {
                if (child is Border b)
                {
                    var selected = b.Tag == _selectedProfileView;
                    b.Background = selected
                        ? Application.Current?.FindResource("BrBgElevated") as IBrush ?? Brushes.Transparent
                        : Application.Current?.FindResource("BrBgCard") as IBrush ?? Brushes.Transparent;
                    b.BorderBrush = selected
                        ? Application.Current?.FindResource("BrAccent") as IBrush ?? Brushes.White
                        : Application.Current?.FindResource("BrBorderSubtle") as IBrush ?? Brushes.DimGray;
                    b.BorderThickness = selected ? new Thickness(1.5) : new Thickness(1);
                    b.BoxShadow = selected
                        ? BoxShadows.Parse("0 8 24 -4 #70000000, 0 0 14 0 #308B73F8")
                        : BoxShadows.Parse("0 2 8 -2 #30000000");
                }
            }
        }

        private void UpdateProfileViewButtons(string defaultName)
        {
            var btnEdit = this.FindControl<Button>("BtnEditProfileView");
            var btnDup = this.FindControl<Button>("BtnDuplicateProfileView");
            var btnDel = this.FindControl<Button>("BtnDeleteProfileView");
            var btnDef = this.FindControl<Button>("BtnSetDefaultView");
            var btnExp = this.FindControl<Button>("BtnExportProfileView");

            bool hasSelection = _selectedProfileView != null;
            if (btnEdit != null) btnEdit.IsEnabled = hasSelection && !(_selectedProfileView?.IsBuiltIn ?? true);
            if (btnDup != null) btnDup.IsEnabled = hasSelection;
            if (btnDel != null) btnDel.IsEnabled = hasSelection && !(_selectedProfileView?.IsBuiltIn ?? true);
            if (btnDef != null) btnDef.IsEnabled = hasSelection && !(_selectedProfileView?.Name.Equals(defaultName, StringComparison.OrdinalIgnoreCase) ?? false);
            if (btnExp != null) btnExp.IsEnabled = hasSelection;
        }

        internal async void BtnExportProfileView_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                if (_selectedProfileView == null) return;
                var topLevel = TopLevel.GetTopLevel(this);
                if (topLevel == null) return;

                try
                {
                    var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                    {
                        Title = GetResourceString("TxtProfileExportDialogTitle", "Export profile as OptiScaler.ini"),
                        SuggestedFileName = "OptiScaler.ini",
                        DefaultExtension = "ini",
                        FileTypeChoices = new[]
                        {
                            new FilePickerFileType(GetResourceString("TxtFilterIniFiles", "INI files")) { Patterns = new[] { "*.ini" } }
                        }
                    });

                    if (file == null) return;

                    var templatePath = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "OptiScaler_example.ini");
                    var iniContent = _profileService.GenerateOptiScalerIni(_selectedProfileView, templatePath);
                    await using var stream = await file.OpenWriteAsync();
                    await using var writer = new System.IO.StreamWriter(stream);
                    await writer.WriteAsync(iniContent);
                }
                catch (Exception ex)
                {
                    try
                    {
                        await new ConfirmDialog(this,
                        GetResourceString("TxtProfileExportErrorTitle", "Export Error"),
                        UserErrorFormatter.Format(GetResourceString("TxtProfileExportErrorFormat", "Failed to export profile: {0}"), ex))
                        .ShowDialog<object>(this);
                    }
                    catch { DebugWindow.Log($"[MainWindow] Failed to show export error: {ex.Message}"); }
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnExportProfileView_Click));
            }
        }

        internal void TxtProfileSearchView_TextChanged(object? sender, TextChangedEventArgs e)
        {
            if (sender is TextBox tb)
            {
                _profileSearchTextView = tb.Text?.Trim() ?? string.Empty;
                LoadProfilesView(forceRefresh: false);
            }
        }

        internal void BtnNewProfileView_Click(object? sender, RoutedEventArgs e)
        {
            var newProfile = OptiScalerProfile.CreateEmpty();
            OpenProfileEditor(newProfile, isNewProfile: true);
        }

        internal async void BtnImportProfileView_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                var topLevel = TopLevel.GetTopLevel(this);
                if (topLevel == null) return;

                try
                {
                    var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                    {
                        Title = GetResourceString("TxtProfileImportDialogTitle", "Import OptiScaler .ini"),
                        AllowMultiple = false,
                        FileTypeFilter = new[]
                        {
                            new FilePickerFileType(GetResourceString("TxtFilterIniFiles", "INI files")) { Patterns = new[] { "*.ini" } },
                            new FilePickerFileType(GetResourceString("TxtFilterAllFiles", "All files")) { Patterns = new[] { "*.*" } }
                        }
                    });

                    if (files.Count == 0) return;

                    var path = files[0].Path.IsAbsoluteUri ? files[0].Path.LocalPath : files[0].TryGetLocalPath();
                    if (string.IsNullOrEmpty(path)) return;

                    Dictionary<string, Dictionary<string, string>> iniSettings;
                    try
                    {
                        iniSettings = ParseIniFile(path);
                    }
                    catch (Exception ex)
                    {
                        await new ConfirmDialog(this,
                            GetResourceString("TxtProfileImportFailedTitle", "Import Failed"),
                            UserErrorFormatter.Format(GetResourceString("TxtProfileImportReadErrorFormat", "Could not read the file:\n{0}"), ex),
                            isAlert: true).ShowDialog<object>(this);
                        return;
                    }

                    if (iniSettings.Count == 0)
                    {
                        await new ConfirmDialog(this,
                            GetResourceString("TxtProfileImportFailedTitle", "Import Failed"),
                            GetResourceString("TxtProfileImportNoSections", "The selected file contains no recognisable sections."),
                            isAlert: true).ShowDialog<object>(this);
                        return;
                    }

                    // Pre-populate a new profile and let the user set name/description in the editor
                    var profile = OptiScalerProfile.CreateEmpty();
                    profile.Name = System.IO.Path.GetFileNameWithoutExtension(path);
                    profile.Description = string.Format(
                        GetResourceString("TxtProfileImportedFromFormat", "Imported from {0}"),
                        System.IO.Path.GetFileName(path));
                    profile.IniSettings = iniSettings;
                    OpenProfileEditor(profile, isNewProfile: true);
                }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[MainWindow] Import profile failed: {ex.Message}");
                    try
                    {
                        await new ConfirmDialog(this,
                            GetResourceString("TxtProfileImportFailedTitle", "Import Failed"),
                            UserErrorFormatter.Format(GetResourceString("TxtProfileImportErrorFormat", "Could not import the profile:\n{0}"), ex),
                            isAlert: true).ShowDialog<object>(this);
                    }
                    catch { }
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnImportProfileView_Click));
            }
        }

        /// <summary>
        /// Minimal INI parser: ignores comment lines (;) and blank lines,
        /// collects [Section] → key=value pairs, skips "=auto" values.
        /// </summary>
        private static Dictionary<string, Dictionary<string, string>> ParseIniFile(string path)
        {
            var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            var currentSection = string.Empty;

            foreach (var rawLine in System.IO.File.ReadLines(path))
            {
                var line = rawLine.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith(';') || line.StartsWith('#'))
                    continue;

                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    currentSection = line[1..^1].Trim();
                    if (!result.ContainsKey(currentSection))
                        result[currentSection] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    continue;
                }

                if (string.IsNullOrEmpty(currentSection)) continue;

                var eqIdx = line.IndexOf('=');
                if (eqIdx <= 0) continue;

                var key = line[..eqIdx].Trim();
                var value = line[(eqIdx + 1)..].Trim();

                // Strip inline comments
                var commentIdx = value.IndexOf(';');
                if (commentIdx >= 0) value = value[..commentIdx].Trim();

                if (string.IsNullOrEmpty(key)) continue;

                // Only store non-default values
                if (!string.Equals(value, "auto", StringComparison.OrdinalIgnoreCase))
                    result[currentSection][key] = value;
            }

            // Remove empty sections
            foreach (var key in new List<string>(result.Keys))
                if (result[key].Count == 0) result.Remove(key);

            return result;
        }

        internal void BtnSetDefaultView_Click(object? sender, RoutedEventArgs e)
        {
            if (_selectedProfileView == null) return;
            _componentService.Config.DefaultProfileName = _selectedProfileView.Name;
            _componentService.SaveConfiguration();
            LoadProfilesView();
        }

        internal void BtnEditProfileView_Click(object? sender, RoutedEventArgs e)
        {
            if (_selectedProfileView == null) return;
            var wasDefault = _selectedProfileView.Name.Equals(_componentService.Config.DefaultProfileName, StringComparison.OrdinalIgnoreCase);
            OpenProfileEditor(_selectedProfileView, isNewProfile: false, wasDefault: wasDefault);
        }

        internal void BtnDuplicateProfileView_Click(object? sender, RoutedEventArgs e)
        {
            if (_selectedProfileView == null) return;
            var dup = _selectedProfileView.Clone();
            dup.Name = $"{_selectedProfileView.Name} (Copy)";
            dup.IsBuiltIn = false;
            OpenProfileEditor(dup, isNewProfile: true);
        }

        internal async void BtnDeleteProfileView_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                if (_selectedProfileView == null) return;
                var dialog = new ConfirmDialog(this,
                    GetResourceString("TxtProfileDeleteTitle", "Delete Profile"),
                    string.Format(GetResourceString("TxtProfileDeleteMsgFormat", "Are you sure you want to delete '{0}'?"), _selectedProfileView.Name),
                    false);
                var result = await dialog.ShowDialog<bool>(this);
                if (!result) return;
                try
                {
                    var wasDefault = _selectedProfileView.Name.Equals(_componentService.Config.DefaultProfileName, StringComparison.OrdinalIgnoreCase);
                    _profileService.DeleteProfile(_selectedProfileView);
                    if (wasDefault)
                    {
                        _componentService.Config.DefaultProfileName = OptiScalerProfile.BuiltInDefaultName;
                        _componentService.SaveConfiguration();
                    }
                    _selectedProfileView = null;
                    LoadProfilesView();
                }
                catch (Exception ex)
                {
                    await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                        UserErrorFormatter.Format(GetResourceString("TxtProfileDeleteErrorFormat", "Failed to delete profile: {0}"), ex))
                        .ShowDialog<object>(this);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnDeleteProfileView_Click));
            }
        }
    }
}
