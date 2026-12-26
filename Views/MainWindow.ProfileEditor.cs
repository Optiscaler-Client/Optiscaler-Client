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
        private OptiScalerProfile? _editorProfile;

        private bool _editorIsNewProfile;

        private bool _editorWasDefault;

        private Dictionary<string, Dictionary<string, SettingControlRef>> _editorSettingControls = new();

        private SettingsSchema? _editorSchema;

        private LayoutSettings _editorLayout = new();

        private WrapPanel? _editorSectionsWrap;

        private Button? _editorKeyCaptureButton;

        private string? _editorKeyCapturePreviousValue;

        private string _editorSearchText = string.Empty;

        private StackPanel? _editorSidebarNav;

        private Dictionary<string, Border> _editorSectionBorders = new();

        private bool _editorIsEasyMode = true;

        private void OpenProfileEditor(OptiScalerProfile profile, bool isNewProfile, bool wasDefault = false)
        {
            IsProfileEditorOpen = true;
            _editorProfile = profile;
            _editorIsNewProfile = isNewProfile;
            _editorWasDefault = wasDefault;
            _editorSettingControls = new();
            _editorSchema = null;
            _editorSearchText = string.Empty;
            _editorIsEasyMode = true;

            var titleBlock = this.FindControl<TextBlock>("TxtEditorTitle");
            if (titleBlock != null)
                titleBlock.Text = isNewProfile
                    ? GetResourceString("TxtEditorNewTitle", "New Profile")
                    : string.Format(GetResourceString("TxtEditorEditTitleFmt", "Edit: {0}"), profile.Name);

            var txtName = this.FindControl<TextBox>("TxtProfileNameEd");
            if (txtName != null)
            {
                txtName.Text = profile.Name;
                txtName.IsReadOnly = profile.IsBuiltIn;
            }

            var txtDesc = this.FindControl<TextBox>("TxtDescriptionEd");
            if (txtDesc != null) txtDesc.Text = profile.Description;

            var txtSearch = this.FindControl<TextBox>("TxtSettingsSearchEd");
            if (txtSearch != null) txtSearch.Text = string.Empty;

            UpdateEditorModeButtons();
            EditorSyncSchemaValues(fromEasyToAdvanced: false);
            BuildEditorSettingsUI();
            SwitchToView("ViewProfileEditor");

            // Explicitly focus the first item so the Gamepad has an immediate anchor
            txtName?.Focus();
        }

        private void BuildEditorSettingsUI()
        {
            var sectionsWrap = this.FindControl<WrapPanel>("SectionsWrapEd");
            var sidebarNav = this.FindControl<StackPanel>("SidebarNavEd");
            if (sectionsWrap == null || sidebarNav == null || _editorProfile == null) return;

            _editorSectionsWrap = sectionsWrap;
            _editorSidebarNav = sidebarNav;
            sectionsWrap.Children.Clear();

            while (sidebarNav.Children.Count > 1)
                sidebarNav.Children.RemoveAt(1);

            _editorSectionBorders.Clear();
            _editorSettingControls.Clear();

            string schemaFileName = _editorIsEasyMode ? "easy_profile_editor_schema.json" : "profile_editor_schema.json";
            // Single asset loader also treats an unreadable/corrupt file as "not found".
            if (!AssetConfigLoader.Instance.TryRead(schemaFileName, out var json))
            {
                sectionsWrap.Children.Add(new TextBlock
                {
                    Text = string.Format(GetResourceString("TxtProfileSchemaNotFoundFormat",
                        "Error: Settings schema file not found: {0}"), schemaFileName)
                });
                return;
            }

            try
            {
                _editorSchema = JsonSerializer.Deserialize<SettingsSchema>(json);
            }
            catch (Exception ex)
            {
                sectionsWrap.Children.Add(new TextBlock
                {
                    Text = UserErrorFormatter.Format(GetResourceString("TxtProfileSchemaParseErrorFormat", "Error parsing schema: {0}"), ex)
                });
                return;
            }

            if (_editorSchema?.Sections == null) return;
            _editorLayout = _editorSchema.Layout ?? new LayoutSettings();

            foreach (var section in _editorSchema.Sections)
            {
                var sectionName = section.Name;
                if (string.IsNullOrEmpty(sectionName)) continue;

                if (!_editorSettingControls.ContainsKey(sectionName))
                    _editorSettingControls[sectionName] = new Dictionary<string, SettingControlRef>();

                if (!_editorProfile.IniSettings.ContainsKey(sectionName))
                    _editorProfile.IniSettings[sectionName] = new Dictionary<string, string>();

                var sectionCard = BuildEditorSectionCard(sectionName, section);
                if (sectionCard != null)
                {
                    sectionsWrap.Children.Add(sectionCard);
                    _editorSectionBorders[sectionName] = sectionCard;

                    var navButton = new Button
                    {
                        Content = sectionName,
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left,
                        Padding = new Thickness(12, 8),
                        FontSize = 12,
                        Tag = sectionName,
                        Margin = new Thickness(0, 0, 8, 0)
                    };
                    navButton.Classes.Add("BtnSecondary");
                    navButton.Click += EditorNavButton_Click;
                    sidebarNav.Children.Add(navButton);
                }
            }

            UpdateEditorWrapLayout();
        }

        private Border BuildEditorSectionCard(string sectionName, SchemaSection section)
        {
            var cardContent = new StackPanel { Spacing = 10 };
            cardContent.Children.Add(new TextBlock
            {
                Text = sectionName,
                FontSize = 15,
                FontWeight = Avalonia.Media.FontWeight.Bold,
                Foreground = Application.Current?.FindResource("BrTextPrimary") as Avalonia.Media.IBrush ?? Avalonia.Media.Brushes.White
            });

            var columns = Math.Max(1, section.Columns);
            var rows = Math.Max(1, section.Rows);
            var sectionGrid = new Grid();
            for (int i = 0; i < columns; i++)
                sectionGrid.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
            for (int i = 0; i < rows; i++)
                sectionGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            var visibleCount = 0;
            if (section.Settings != null)
            {
                foreach (var setting in section.Settings)
                {
                    if (string.IsNullOrEmpty(setting.Key)) continue;
                    if (!string.IsNullOrWhiteSpace(_editorSearchText))
                    {
                        var labelL = (setting.Label ?? setting.Key).ToLowerInvariant();
                        var ttL = (setting.Tooltip ?? "").ToLowerInvariant();
                        var searchL = _editorSearchText.ToLowerInvariant();
                        if (!labelL.Contains(searchL) && !ttL.Contains(searchL)) continue;
                    }

                    visibleCount++;
                    var settingPanel = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 12, 12) };
                    var labelRow = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6 };
                    labelRow.Children.Add(new TextBlock
                    {
                        Text = setting.Label ?? setting.Key,
                        FontSize = 12,
                        Foreground = Application.Current?.FindResource("BrTextSecondary") as Avalonia.Media.IBrush ?? Avalonia.Media.Brushes.Gray
                    });

                    if (!string.IsNullOrWhiteSpace(setting.Tooltip))
                    {
                        var tooltipIcon = new Border
                        {
                            Width = 16,
                            Height = 16,
                            CornerRadius = new CornerRadius(8),
                            BorderThickness = new Thickness(1),
                            BorderBrush = Application.Current?.FindResource("BrBorderSubtle") as Avalonia.Media.IBrush ?? Avalonia.Media.Brushes.DimGray,
                            Background = Application.Current?.FindResource("BrBgCard") as Avalonia.Media.IBrush ?? Avalonia.Media.Brushes.Transparent,
                            Child = new TextBlock
                            {
                                Text = "?",
                                FontSize = 10,
                                FontWeight = Avalonia.Media.FontWeight.Bold,
                                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                                Foreground = Application.Current?.FindResource("BrTextSecondary") as Avalonia.Media.IBrush ?? Avalonia.Media.Brushes.Gray
                            }
                        };
                        ToolTip.SetTip(tooltipIcon, setting.Tooltip);
                        labelRow.Children.Add(tooltipIcon);
                    }

                    settingPanel.Children.Add(labelRow);

                    var hasValue = _editorProfile!.IniSettings[sectionName].TryGetValue(setting.Key, out var currentValue);
                    if (!hasValue || string.IsNullOrWhiteSpace(currentValue))
                        currentValue = string.Equals(setting.Key, "ShortcutKey", StringComparison.OrdinalIgnoreCase) ? "0x2D" : "auto";

                    Control settingControl;
                    SettingControlRef settingRef;

                    if (string.Equals(setting.ControlType, "keybind", StringComparison.OrdinalIgnoreCase))
                    {
                        var kb = BuildEditorKeybindButton(currentValue);
                        settingControl = kb;
                        settingRef = new SettingControlRef(settingControl, () => kb.Tag?.ToString() ?? "auto", setting.AppliesTo);
                    }
                    else if (string.Equals(setting.ControlType, "text", StringComparison.OrdinalIgnoreCase))
                    {
                        var tb = new TextBox { Text = currentValue == "auto" ? "" : currentValue, Watermark = "auto", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
                        settingControl = tb;
                        settingRef = new SettingControlRef(settingControl, () => string.IsNullOrWhiteSpace(tb.Text) ? "auto" : tb.Text, setting.AppliesTo);
                    }
                    else if (string.Equals(setting.ControlType, "folderpath", StringComparison.OrdinalIgnoreCase))
                    {
                        var pathPanel = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
                        var pathTb = new TextBox { Text = currentValue == "auto" ? "" : currentValue, Watermark = "auto", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, MinWidth = 180 };
                        var browseBtn = new Button { Content = "Browse...", Padding = new Thickness(12, 6), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch };
                        browseBtn.Click += async (s, e) =>
                        {
                            try
                            {
                                var tl = TopLevel.GetTopLevel(this);
                                if (tl == null) return;
                                var fp = await tl.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Select Folder", AllowMultiple = false });
                                if (fp.Count == 0) return;
                                var selectedPath = fp[0].Path.IsAbsoluteUri ? fp[0].Path.LocalPath : fp[0].TryGetLocalPath();
                                if (!string.IsNullOrEmpty(selectedPath))
                                    pathTb.Text = selectedPath;
                            }
                            catch (Exception ex)
                            {
                                DebugWindow.Log($"[ProfileEditor] Folder picker failed: {ex.Message}");
                            }
                        };
                        pathPanel.Children.Add(pathTb);
                        pathPanel.Children.Add(browseBtn);
                        settingControl = pathPanel;
                        settingRef = new SettingControlRef(settingControl, () => string.IsNullOrWhiteSpace(pathTb.Text) ? "auto" : pathTb.Text, setting.AppliesTo);
                    }
                    else
                    {
                        var combo = new ComboBox { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
                        var optionItems = BuildEditorOptionItems(setting);
                        foreach (var opt in optionItems) combo.Items.Add(opt);
                        combo.SelectedItem = optionItems.FirstOrDefault(x => x.Value == currentValue) ?? optionItems.FirstOrDefault();
                        settingControl = combo;
                        settingRef = new SettingControlRef(settingControl, () => combo.SelectedItem is OptionItem oi ? oi.Value : "auto", setting.AppliesTo);
                    }

                    _editorSettingControls[sectionName][setting.Key] = settingRef;
                    settingPanel.Children.Add(settingControl);
                    Grid.SetRow(settingPanel, Math.Clamp(setting.Row, 0, rows - 1));
                    Grid.SetColumn(settingPanel, Math.Clamp(setting.Column, 0, columns - 1));
                    sectionGrid.Children.Add(settingPanel);
                }
            }

            if (visibleCount == 0 && !string.IsNullOrWhiteSpace(_editorSearchText))
                return null!;

            cardContent.Children.Add(sectionGrid);
            return new Border
            {
                Background = Application.Current?.FindResource("BrBgCard") as Avalonia.Media.IBrush ?? Avalonia.Media.Brushes.Transparent,
                BorderBrush = Application.Current?.FindResource("BrBorderSubtle") as Avalonia.Media.IBrush ?? Avalonia.Media.Brushes.DimGray,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(16),
                Margin = new Thickness(0, 0, _editorLayout.ColumnGap, _editorLayout.RowGap),
                Child = cardContent
            };
        }

        private static List<OptionItem> BuildEditorOptionItems(SchemaSetting setting)
        {
            var items = new List<OptionItem>();
            foreach (var option in setting.Options ?? new List<OptionEntry>())
            {
                var value = option.Value ?? string.Empty;
                if (string.IsNullOrWhiteSpace(value)) continue;
                items.Add(new OptionItem(value, string.IsNullOrWhiteSpace(option.Label) ? value : option.Label!));
            }
            return items;
        }

        private void UpdateEditorWrapLayout()
        {
            if (_editorSectionsWrap == null) return;
            var availableWidth = _editorSectionsWrap.Bounds.Width;
            if (availableWidth <= 0)
                availableWidth = Math.Max(0, Bounds.Width - 120);
            var columns = CalculateEditorColumns(_editorLayout, availableWidth);
            var gap = _editorLayout.ColumnGap;
            var cardWidth = (availableWidth - (columns - 1) * gap) / columns;
            cardWidth = Math.Clamp(cardWidth, _editorLayout.CardMinWidth, _editorLayout.CardMaxWidth);
            _editorSectionsWrap.ItemWidth = cardWidth;
        }

        private static int CalculateEditorColumns(LayoutSettings layout, double width)
        {
            int columns = 1;
            if (layout.Breakpoints != null)
                foreach (var bp in layout.Breakpoints.OrderBy(b => b.MinWidth))
                    if (width >= bp.MinWidth) columns = bp.Columns;
            columns = Math.Min(layout.MaxColumns, Math.Max(1, columns));
            while (columns > 1)
            {
                if ((width - (columns - 1) * layout.ColumnGap) / columns >= layout.CardMinWidth) break;
                columns--;
            }
            return Math.Max(1, columns);
        }

        private async void EditorNavButton_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    if (sender is Button button && button.Tag is string sectionName && _editorSectionBorders.TryGetValue(sectionName, out var sectionBorder))
                    {
                        var scrollViewer = this.FindControl<ScrollViewer>("SettingsScrollViewerEd");
                        if (scrollViewer != null && _editorSectionsWrap != null)
                        {
                            await Task.Delay(10);
                            scrollViewer.InvalidateMeasure();
                            scrollViewer.InvalidateArrange();
                            _editorSectionsWrap.InvalidateMeasure();
                            _editorSectionsWrap.InvalidateArrange();
                            await Task.Delay(50);
                            var transform = sectionBorder.TransformToVisual(_editorSectionsWrap);
                            if (transform.HasValue)
                            {
                                var position = transform.Value.Transform(new Point(0, 0));
                                scrollViewer.Offset = new Vector(0, Math.Max(0, position.Y - 20));
                            }
                        }
                    }
                }
                catch (Exception ex) { DebugWindow.Log($"[MainWindow] Editor nav scroll failed: {ex.Message}"); }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(EditorNavButton_Click));
            }
        }

        public Control? GetFirstSettingControlForSection(string sectionName)
        {
            if (_editorSectionBorders.TryGetValue(sectionName, out var sectionBorder))
            {
                return sectionBorder.GetVisualDescendants()
                    .OfType<Control>()
                    .FirstOrDefault(c => c.Focusable && c.IsVisible && (c is TextBox || c is ComboBox || c is Button));
            }
            return null;
        }

        internal void TxtSettingsSearchEd_TextChanged(object? sender, TextChangedEventArgs e)
        {
            if (sender is TextBox tb)
            {
                // Rebuilding the controls would otherwise discard edits made since the last sync.
                EditorFlushControlValues();
                _editorSearchText = tb.Text?.Trim() ?? string.Empty;
                BuildEditorSettingsUI();
            }
        }

        internal void BtnEasyModeEd_Click(object? sender, RoutedEventArgs e)
        {
            if (_editorIsEasyMode) return;
            EditorFlushControlValues();
            EditorSyncSchemaValues(fromEasyToAdvanced: false);
            _editorIsEasyMode = true;
            UpdateEditorModeButtons();
            BuildEditorSettingsUI();
        }

        internal void BtnAdvancedModeEd_Click(object? sender, RoutedEventArgs e)
        {
            if (!_editorIsEasyMode) return;
            EditorFlushControlValues();
            EditorSyncSchemaValues(fromEasyToAdvanced: true);
            _editorIsEasyMode = false;
            UpdateEditorModeButtons();
            BuildEditorSettingsUI();
        }

        private void EditorFlushControlValues()
        {
            if (_editorProfile == null) return;
            foreach (var section in _editorSettingControls)
            {
                if (!_editorProfile.IniSettings.ContainsKey(section.Key))
                    _editorProfile.IniSettings[section.Key] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var setting in section.Value)
                    _editorProfile.IniSettings[section.Key][setting.Key] = setting.Value.ValueGetter?.Invoke() ?? "auto";
            }
        }

        private void EditorSyncSchemaValues(bool fromEasyToAdvanced)
        {
            if (_editorProfile == null) return;
            try
            {
                if (!AssetConfigLoader.Instance.TryRead("easy_profile_editor_schema.json", out var easyJson) ||
                    !AssetConfigLoader.Instance.TryRead("profile_editor_schema.json", out var masterJson)) return;

                var easySchema = JsonSerializer.Deserialize<SettingsSchema>(easyJson);
                var masterSchema = JsonSerializer.Deserialize<SettingsSchema>(masterJson);
                if (easySchema?.Sections == null || masterSchema?.Sections == null) return;

                // key -> canonical section name
                var keyToSection = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var sec in masterSchema.Sections)
                {
                    if (sec?.Settings == null || string.IsNullOrWhiteSpace(sec.Name)) continue;
                    foreach (var s in sec.Settings)
                        if (!string.IsNullOrWhiteSpace(s.Key) && !keyToSection.ContainsKey(s.Key))
                            keyToSection[s.Key] = sec.Name!;
                }

                foreach (var easySection in easySchema.Sections)
                {
                    if (easySection?.Settings == null || string.IsNullOrWhiteSpace(easySection.Name)) continue;
                    if (!_editorProfile.IniSettings.ContainsKey(easySection.Name))
                        _editorProfile.IniSettings[easySection.Name] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

                    foreach (var s in easySection.Settings)
                    {
                        if (s == null || string.IsNullOrWhiteSpace(s.Key)) continue;

                        bool hasAppliesTo = s.AppliesTo != null && s.AppliesTo.Count > 0;

                        if (!hasAppliesTo)
                        {
                            // passthrough key: sync directly with its canonical section
                            if (!keyToSection.TryGetValue(s.Key, out var passCanon)) continue;
                            if (fromEasyToAdvanced)
                            {
                                if (_editorProfile.IniSettings[easySection.Name].TryGetValue(s.Key, out var v) && !string.IsNullOrWhiteSpace(v))
                                {
                                    if (!_editorProfile.IniSettings.ContainsKey(passCanon))
                                        _editorProfile.IniSettings[passCanon] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                                    _editorProfile.IniSettings[passCanon][s.Key] = v;
                                }
                            }
                            else
                            {
                                if (_editorProfile.IniSettings.ContainsKey(passCanon) &&
                                    _editorProfile.IniSettings[passCanon].TryGetValue(s.Key, out var cv) && !string.IsNullOrWhiteSpace(cv))
                                    _editorProfile.IniSettings[easySection.Name][s.Key] = cv;
                            }
                            continue;
                        }

                        if (fromEasyToAdvanced)
                        {
                            if (!_editorProfile.IniSettings[easySection.Name].TryGetValue(s.Key, out var easyVal) || string.IsNullOrWhiteSpace(easyVal)) continue;
                            foreach (var targetKey in s.AppliesTo!)
                            {
                                if (string.IsNullOrWhiteSpace(targetKey)) continue;
                                if (keyToSection.TryGetValue(targetKey, out var canon))
                                {
                                    if (!_editorProfile.IniSettings.ContainsKey(canon))
                                        _editorProfile.IniSettings[canon] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                                    _editorProfile.IniSettings[canon][targetKey] = easyVal;
                                }
                            }
                        }
                        else
                        {
                            foreach (var targetKey in s.AppliesTo!)
                            {
                                if (string.IsNullOrWhiteSpace(targetKey)) continue;
                                if (keyToSection.TryGetValue(targetKey, out var canon) &&
                                    _editorProfile.IniSettings.ContainsKey(canon) &&
                                    _editorProfile.IniSettings[canon].TryGetValue(targetKey, out var canVal) &&
                                    !string.IsNullOrWhiteSpace(canVal))
                                {
                                    _editorProfile.IniSettings[easySection.Name][s.Key] = canVal;
                                    break;
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex) { DebugWindow.Log($"[MainWindow] Profile sync failed: {ex.Message}"); }
        }

        private void UpdateEditorModeButtons()
        {
            var btnEasy = this.FindControl<Button>("BtnEasyModeEd");
            var btnAdv = this.FindControl<Button>("BtnAdvancedModeEd");
            if (btnEasy == null || btnAdv == null) return;
            if (_editorIsEasyMode)
            {
                btnEasy.Classes.Remove("BtnSecondary"); btnEasy.Classes.Add("BtnPrimary");
                btnAdv.Classes.Remove("BtnPrimary"); btnAdv.Classes.Add("BtnSecondary");
            }
            else
            {
                btnEasy.Classes.Remove("BtnPrimary"); btnEasy.Classes.Add("BtnSecondary");
                btnAdv.Classes.Remove("BtnSecondary"); btnAdv.Classes.Add("BtnPrimary");
            }
        }

        internal void BtnEditorBack_Click(object? sender, RoutedEventArgs e)
        {
            _editorKeyCaptureButton = null;
            IsProfileEditorOpen = false;
            SwitchToView("ViewProfiles");
            this.FindControl<Button>("BtnNewProfileView")?.Focus();
        }

        internal void BtnEditorSave_Click(object? sender, RoutedEventArgs e)
        {
            if (_editorProfile == null) return;
            var txtName = this.FindControl<TextBox>("TxtProfileNameEd");
            var txtDesc = this.FindControl<TextBox>("TxtDescriptionEd");
            if (txtName == null || string.IsNullOrWhiteSpace(txtName.Text)) return;

            if (!_editorProfile.IsBuiltIn)
                _editorProfile.Name = txtName.Text.Trim();
            _editorProfile.Description = txtDesc?.Text?.Trim() ?? "";

            // Flush all current control values then sync Easy→canonical
            EditorFlushControlValues();
            if (_editorIsEasyMode)
                EditorSyncSchemaValues(fromEasyToAdvanced: true);

            try
            {
                _profileService.SaveProfile(_editorProfile, isBuiltIn: false);
                if (_editorWasDefault)
                {
                    _componentService.Config.DefaultProfileName = _editorProfile.Name;
                    _componentService.SaveConfiguration();
                }
                _editorKeyCaptureButton = null;
                IsProfileEditorOpen = false;
                SwitchToView("ViewProfiles");
                LoadProfilesView();
                this.FindControl<Button>("BtnNewProfileView")?.Focus();
            }
            catch (Exception ex)
            {
                SafeFireAndForget.Run(() => new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                    UserErrorFormatter.Format(GetResourceString("TxtProfileSaveErrorFormat", "Failed to save profile: {0}"), ex))
                    .ShowDialog<object>(this), context: nameof(BtnEditorSave_Click));
            }
        }

        private Button BuildEditorKeybindButton(string value)
        {
            var button = new Button
            {
                Height = 32,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                Content = EditorFormatKeybindLabel(value),
                Tag = value
            };
            button.Click += (_, __) => BeginEditorKeyCapture(button);
            return button;
        }

        private void BeginEditorKeyCapture(Button button)
        {
            _editorKeyCaptureButton = button;
            _editorKeyCapturePreviousValue = button.Tag?.ToString() ?? "auto";
            button.Content = "Press a key...";
        }

        private void HandleEditorKeyCapture(object? sender, KeyEventArgs e)
        {
            if (_editorKeyCaptureButton == null) return;
            e.Handled = true;
            var key = e.Key;
            if (key == Key.Escape)
            {
                SetEditorKeybindValue(_editorKeyCaptureButton, _editorKeyCapturePreviousValue ?? "auto");
                _editorKeyCaptureButton = null;
                _editorKeyCapturePreviousValue = null;
                return;
            }
            string? newValue = key switch
            {
                Key.Back => "auto",
                Key.Delete => "-1",
                _ => TryMapEditorKeyToVirtualKey(key)
            };
            SetEditorKeybindValue(_editorKeyCaptureButton, string.IsNullOrWhiteSpace(newValue) ? (_editorKeyCapturePreviousValue ?? "auto") : newValue);
            _editorKeyCaptureButton = null;
            _editorKeyCapturePreviousValue = null;
        }

        private void SetEditorKeybindValue(Button button, string value)
        {
            button.Tag = value;
            button.Content = EditorFormatKeybindLabel(value);
        }

        private static string? TryMapEditorKeyToVirtualKey(Key key)
        {
            if (key >= Key.A && key <= Key.Z) return $"0x{0x41 + (key - Key.A):X2}";
            if (key >= Key.D0 && key <= Key.D9) return $"0x{0x30 + (key - Key.D0):X2}";
            if (key >= Key.NumPad0 && key <= Key.NumPad9) return $"0x{0x60 + (key - Key.NumPad0):X2}";
            if (key >= Key.F1 && key <= Key.F12) return $"0x{0x70 + (key - Key.F1):X2}";
            return key switch
            {
                Key.Insert => "0x2D",
                Key.Home => "0x24",
                Key.End => "0x23",
                Key.PageUp => "0x21",
                Key.PageDown => "0x22",
                Key.Back => "0x08",
                Key.Tab => "0x09",
                Key.Enter => "0x0D",
                Key.Space => "0x20",
                Key.Left => "0x25",
                Key.Up => "0x26",
                Key.Right => "0x27",
                Key.Down => "0x28",
                Key.Delete => "0x2E",
                Key.Escape => "0x1B",
                Key.LeftShift or Key.RightShift => "0x10",
                Key.LeftCtrl or Key.RightCtrl => "0x11",
                Key.LeftAlt or Key.RightAlt => "0x12",
                Key.CapsLock => "0x14",
                Key.PrintScreen => "0x2C",
                Key.Pause => "0x13",
                _ => null
            };
        }

        private static string EditorFormatKeybindLabel(string value)
        {
            if (string.Equals(value, "auto", StringComparison.OrdinalIgnoreCase)) return "Auto";
            if (value == "-1") return "Disabled";
            var normalized = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? value[2..] : value;
            if (int.TryParse(normalized, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                return EditorGetVirtualKeyLabel(code);
            return value;
        }

        private static string EditorGetVirtualKeyLabel(int code)
        {
            if (code >= 0x41 && code <= 0x5A) return ((char)code).ToString();
            if (code >= 0x30 && code <= 0x39) return ((char)code).ToString();
            if (code >= 0x70 && code <= 0x7B) return $"F{code - 0x6F}";
            return code switch
            {
                0x2D => "Insert",
                0x24 => "Home",
                0x23 => "End",
                0x21 => "Page Up",
                0x22 => "Page Down",
                0x08 => "Backspace",
                0x09 => "Tab",
                0x0D => "Enter",
                0x20 => "Space",
                0x25 => "Left",
                0x26 => "Up",
                0x27 => "Right",
                0x28 => "Down",
                0x2E => "Delete",
                0x1B => "Escape",
                0x10 => "Shift",
                0x11 => "Ctrl",
                0x12 => "Alt",
                0x14 => "Caps Lock",
                0x2C => "Print Screen",
                0x13 => "Pause",
                _ => $"Key {code:X2}"
            };
        }
    }
}
