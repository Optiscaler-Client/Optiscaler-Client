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
        private void PopulateHelpContent()
        {
            var sidebar = this.FindControl<StackPanel>("HelpPagesSidebar");
            var contentArea = this.FindControl<StackPanel>("HelpContentArea");

            if (sidebar == null || contentArea == null) return;

            var pages = _helpPageService.LoadHelpPages();

            sidebar.Children.Clear();

            // Process pages in order, grouping consecutive pages with same category
            var i = 0;
            while (i < pages.Count)
            {
                var currentPage = pages[i];

                if (string.IsNullOrEmpty(currentPage.Category))
                {
                    // Regular page without category
                    var button = new Button
                    {
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left,
                        Padding = new Thickness(12, 10),
                        Margin = new Thickness(0, 0, 0, 4),
                        Background = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        Tag = currentPage.Id
                    };

                    var stack = new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal,
                        Spacing = 10
                    };

                    var icon = new TextBlock
                    {
                        Text = currentPage.Icon,
                        FontFamily = new FontFamily("avares://OptiscalerClient/assets/FluentSystemIcons-Regular.ttf#FluentSystemIcons-Regular"),
                        FontSize = 16,
                        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
                    };

                    var title = new TextBlock
                    {
                        Text = string.IsNullOrEmpty(currentPage.TitleKey) ? currentPage.Title : GetResourceString(currentPage.TitleKey, currentPage.Title),
                        FontSize = 14,
                        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
                    };

                    stack.Children.Add(icon);
                    stack.Children.Add(title);
                    button.Content = stack;
                    button.Click += (s, e) => LoadHelpPage(currentPage.Id);

                    sidebar.Children.Add(button);
                    i++;
                }
                else
                {
                    AddHelpCategory(sidebar, pages, ref i);
                }
            }

            LoadHelpPage(_currentHelpPageId);
        }

        private void LoadHelpPage(string pageId)
        {
            _currentHelpPageId = pageId;
            var contentArea = this.FindControl<StackPanel>("HelpContentArea");
            var sidebar = this.FindControl<StackPanel>("HelpPagesSidebar");

            if (contentArea == null) return;

            var pages = _helpPageService.LoadHelpPages();
            var page = pages.Find(p => p.Id == pageId);

            if (page == null) return;

            UpdateSidebarSelection(sidebar, pageId);

            contentArea.Children.Clear();

            // Store the current page font size for use in rendering
            _currentPageFontSize = page.FontSize;

            foreach (var section in page.Sections)
            {
                RenderSection(contentArea, section);
            }
        }

        private void UpdateSidebarSelection(StackPanel? sidebar, string selectedPageId)
        {
            if (sidebar == null) return;

            var activeBg = this.FindResource("BrBgCard") as IBrush ?? Brushes.DimGray;
            var inactiveBg = Brushes.Transparent;
            var activeFg = this.FindResource("BrTextPrimary") as IBrush ?? Brushes.White;
            var inactiveFg = this.FindResource("BrTextSecondary") as IBrush ?? Brushes.Gray;

            foreach (var child in sidebar.Children)
            {
                if (child is Button btn)
                {
                    bool isActive = btn.Tag?.ToString() == selectedPageId;
                    btn.Background = isActive ? activeBg : inactiveBg;

                    if (btn.Content is StackPanel stack)
                    {
                        foreach (var item in stack.Children)
                        {
                            if (item is TextBlock tb)
                            {
                                tb.Foreground = isActive ? activeFg : inactiveFg;
                            }
                        }
                    }
                }
                else if (child is StackPanel categoryContainer)
                {
                    // Check nested buttons inside category containers
                    foreach (var categoryChild in categoryContainer.Children)
                    {
                        if (categoryChild is StackPanel nestedContainer)
                        {
                            // This is the children container with the actual page buttons
                            foreach (var nestedChild in nestedContainer.Children)
                            {
                                if (nestedChild is Button nestedBtn)
                                {
                                    bool isActive = nestedBtn.Tag?.ToString() == selectedPageId;
                                    nestedBtn.Background = isActive ? activeBg : inactiveBg;

                                    if (nestedBtn.Content is StackPanel nestedStack)
                                    {
                                        foreach (var item in nestedStack.Children)
                                        {
                                            if (item is TextBlock tb)
                                            {
                                                tb.Foreground = isActive ? activeFg : inactiveFg;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        private double GetFontSize(double defaultSize, double? itemFontSize = null)
        {
            return itemFontSize ?? _currentPageFontSize ?? defaultSize;
        }

        private void RenderSection(StackPanel container, HelpSection section)
        {
            switch (section.Type)
            {
                case "disclaimer":
                    RenderDisclaimerSection(container, section);
                    break;
                case "guide-button":
                    RenderGuideButton(container);
                    break;
                case "tour-button":
                    RenderQuickTourButton(container);
                    break;
                case "app-info":
                    RenderAppInfo(container);
                    break;
                case "version-management-info":
                    RenderVersionManagementInfo(container);
                    break;
                case "system-info":
                    RenderSystemInfo(container, section);
                    break;
                case "feedback":
                    RenderFeedback(container);
                    break;
                case "donate":
                    RenderDonate(container);
                    break;
                case "text":
                    RenderTextSection(container, section);
                    break;
                case "steps":
                case "list":
                case "faq":
                    RenderListSection(container, section);
                    break;
            }
        }

        private void RenderGuideButton(StackPanel container)
        {
            var title = new TextBlock
            {
                Text = GetResourceString("TxtGuideTitle", "Guide"),
                FontSize = 18,
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 0, 0, 12),
                Foreground = this.FindResource("BrTextPrimary") as IBrush
            };

            var button = new Button
            {
                Content = GetResourceString("TxtBtnGuide", "Open Guide"),
                Padding = new Thickness(16, 12),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 32)
            };
            button.Classes.Add("BtnBase");
            button.Click += BtnGuide_Click2;

            container.Children.Add(title);
            container.Children.Add(button);
        }

        private void RenderQuickTourButton(StackPanel container)
        {
            var title = new TextBlock
            {
                Text = GetResourceString("TxtTourTitle", "Quick tour"),
                FontSize = 18,
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 0, 0, 8),
                Foreground = this.FindResource("BrTextPrimary") as IBrush
            };

            var desc = new TextBlock
            {
                Text = GetResourceString("TxtTourHelpDesc", "A short walkthrough of the basic steps and where to find everything else."),
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12),
                Foreground = this.FindResource("BrTextSecondary") as IBrush
            };

            var button = new Button
            {
                Content = GetResourceString("TxtTourStartBtn", "Start quick tour"),
                Padding = new Thickness(16, 12),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 32)
            };
            button.Classes.Add("BtnBase");
            button.Click += BtnQuickTour_Click;

            container.Children.Add(title);
            container.Children.Add(desc);
            container.Children.Add(button);
        }

        private void RenderDisclaimerSection(StackPanel container, HelpSection section)
        {
            var border = new Border
            {
                Padding = new Thickness(16, 12),
                Margin = new Thickness(0, 0, 0, 24),
                BorderThickness = new Thickness(1),
                Background = this.FindResource("BrBgSurface") as IBrush,
                BorderBrush = this.FindResource("BrBorderSubtle") as IBrush,
                CornerRadius = (CornerRadius)(this.FindResource("RadiusMedium") ?? new CornerRadius(8))
            };

            var stackPanel = new StackPanel();

            if (!string.IsNullOrEmpty(section.Title))
            {
                var title = new TextBlock
                {
                    Text = string.IsNullOrEmpty(section.TitleKey) ? section.Title : GetResourceString(section.TitleKey, section.Title),
                    FontSize = GetFontSize(16, section.FontSize),
                    FontWeight = FontWeight.Bold,
                    Margin = new Thickness(0, 0, 0, 8),
                    Foreground = section.TextColor != null ?
                        new SolidColorBrush(Color.Parse(section.TextColor)) :
                        this.FindResource("BrTextPrimary") as IBrush
                };
                stackPanel.Children.Add(title);
            }

            if (!string.IsNullOrEmpty(section.Content))
            {
                var translatedContent = string.IsNullOrEmpty(section.ContentKey) ? section.Content : GetResourceString(section.ContentKey, section.Content);
                var content = new TextBlock
                {
                    Text = translatedContent!.Replace("\\n", "\n"),
                    FontSize = GetFontSize(14, section.FontSize),
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 20,
                    Foreground = section.TextColor != null ?
                        new SolidColorBrush(Color.Parse(section.TextColor)) :
                        this.FindResource("BrTextSecondary") as IBrush
                };
                stackPanel.Children.Add(content);
            }

            border.Child = stackPanel;
            container.Children.Add(border);
        }

        /// <summary>
        /// Whether a GitHub release newer than the running app was already detected by either
        /// the automatic startup check or a manual "Check for updates" click, per the persisted
        /// <see cref="AppConfiguration.LastNotifiedUpdateVersion"/> (not LastSeenAppVersion,
        /// which tracks the separate welcome/changelog popup). Comparing versions rather than
        /// just checking for a non-empty value means the badge disappears on its own once the
        /// user actually updates to that version or newer, without needing an explicit reset.
        /// </summary>
        private bool TryGetPendingAppUpdate(out string pendingVersion)
        {
            pendingVersion = _componentService.Config.LastNotifiedUpdateVersion ?? string.Empty;
            if (string.IsNullOrEmpty(pendingVersion)) return false;

            return Version.TryParse(pendingVersion, out var pendingVer)
                && Version.TryParse(App.AppVersion, out var currentVer)
                && pendingVer > currentVer;
        }

        private void RenderAppInfo(StackPanel container)
        {
            var title = new TextBlock
            {
                Text = GetResourceString("TxtAppInfoTitle", "Application Info"),
                FontSize = 18,
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 0, 0, 12),
                Foreground = this.FindResource("BrTextPrimary") as IBrush
            };

            var border = new Border
            {
                Padding = new Thickness(16, 12),
                Margin = new Thickness(0, 0, 0, 16),
                BorderThickness = new Thickness(1),
                Background = this.FindResource("BrBgSurface") as IBrush,
                BorderBrush = this.FindResource("BrBorderSubtle") as IBrush,
                CornerRadius = (CornerRadius)(this.FindResource("RadiusMedium") ?? new CornerRadius(8))
            };

            var stack = new StackPanel();

            var appGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            appGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            appGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var appLabel = new TextBlock
            {
                Text = "Optiscaler Client",
                FontWeight = FontWeight.SemiBold,
                FontSize = 15,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Foreground = this.FindResource("BrTextPrimary") as IBrush
            };

            var appVersionStack = new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };

            if (TryGetPendingAppUpdate(out var pendingVersion))
            {
                var badge = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#2A1F4A")),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(8, 4),
                    Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    BorderBrush = this.FindResource("BrAccent") as IBrush
                };

                var badgeFormat = GetResourceString("TxtAppUpdateAvailBadge", "v{0} available");
                var badgeText = new TextBlock
                {
                    Text = string.Format(badgeFormat, pendingVersion),
                    FontSize = 11,
                    Foreground = this.FindResource("BrAccent") as IBrush
                };
                badge.Child = badgeText;
                appVersionStack.Children.Add(badge);
            }

            var appVersion = new TextBlock
            {
                Text = $"v{App.AppVersion}",
                FontWeight = FontWeight.Bold,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Foreground = this.FindResource("BrAccent") as IBrush
            };
            appVersionStack.Children.Add(appVersion);

            Grid.SetColumn(appLabel, 0);
            Grid.SetColumn(appVersionStack, 1);
            appGrid.Children.Add(appLabel);
            appGrid.Children.Add(appVersionStack);

            var dateGrid = new Grid();
            dateGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            dateGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var dateLabel = new TextBlock
            {
                Text = GetResourceString("TxtBuildDateLbl", "Build Date"),
                FontWeight = FontWeight.SemiBold,
                FontSize = 15,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Foreground = this.FindResource("BrTextPrimary") as IBrush
            };

            var dateValue = new TextBlock
            {
                FontWeight = FontWeight.Bold,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Foreground = this.FindResource("BrTextSecondary") as IBrush
            };

            try
            {
                var buildDate = Assembly.GetExecutingAssembly()
                    .GetCustomAttributes<AssemblyMetadataAttribute>()
                    .FirstOrDefault(a => a.Key == "BuildDate")?.Value;
                dateValue.Text = buildDate ?? "Unknown";
            }
            catch
            {
                dateValue.Text = "Unknown";
            }

            Grid.SetColumn(dateLabel, 0);
            Grid.SetColumn(dateValue, 1);
            dateGrid.Children.Add(dateLabel);
            dateGrid.Children.Add(dateValue);

            var checkUpdatesBtn = new Button
            {
                Content = GetResourceString("TxtCheckUpdatesBtn", "Check for updates"),
                Padding = new Thickness(16, 8),
                Margin = new Thickness(0, 12, 0, 0)
            };
            checkUpdatesBtn.Classes.Add("BtnBase");
            checkUpdatesBtn.Click += async (s, e) => await CheckForAppUpdatesAsync(checkUpdatesBtn);

            stack.Children.Add(appGrid);
            stack.Children.Add(dateGrid);
            stack.Children.Add(checkUpdatesBtn);
            border.Child = stack;

            container.Children.Add(title);
            container.Children.Add(border);
        }
        private void AddHelpCategory(StackPanel sidebar, IReadOnlyList<HelpPage> pages, ref int index)
        {
                // Start of a category group - collect all consecutive pages with same category
                var category = pages[index].Category;
                var categoryPages = new List<HelpPage>();

                while (index < pages.Count && pages[index].Category == category)
                {
                    categoryPages.Add(pages[index]);
                    index++;
                }

                // Create expandable category
                var categoryContainer = new StackPanel();

                // Category button (expandable)
                var categoryButton = new Button
                {
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                    HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left,
                    Padding = new Thickness(12, 10),
                    Margin = new Thickness(0, 0, 0, 4),
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Cursor = new Cursor(StandardCursorType.Hand)
                };

                // Remove hover/pressed effects
                categoryButton.Styles.Add(new Style(x => x.OfType<Button>().Class(":pointerover"))
                {
                    Setters = { new Setter(Button.BackgroundProperty, Brushes.Transparent) }
                });
                categoryButton.Styles.Add(new Style(x => x.OfType<Button>().Class(":pressed"))
                {
                    Setters = { new Setter(Button.BackgroundProperty, Brushes.Transparent) }
                });

                var categoryStack = new StackPanel
                {
                    Orientation = Avalonia.Layout.Orientation.Horizontal,
                    Spacing = 10
                };

                var expandIcon = new TextBlock
                {
                    Text = "\uF2A3", // ChevronDown
                    FontFamily = new FontFamily("avares://OptiscalerClient/assets/FluentSystemIcons-Regular.ttf#FluentSystemIcons-Regular"),
                    FontSize = 12,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    Foreground = this.FindResource("BrTextSecondary") as IBrush
                };

                var categoryIcon = new TextBlock
                {
                    Text = "\uF4D3", // Library icon for Guides
                    FontFamily = new FontFamily("avares://OptiscalerClient/assets/FluentSystemIcons-Regular.ttf#FluentSystemIcons-Regular"),
                    FontSize = 16,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    Foreground = this.FindResource("BrTextSecondary") as IBrush
                };

                var categoryTitle = new TextBlock
                {
                    Text = (categoryPages.Count > 0 && !string.IsNullOrEmpty(categoryPages[0].CategoryKey))
                        ? GetResourceString(categoryPages[0].CategoryKey!, category)
                        : category,
                    FontSize = 14,
                    FontWeight = FontWeight.SemiBold,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    Foreground = this.FindResource("BrTextSecondary") as IBrush
                };

                categoryStack.Children.Add(expandIcon);
                categoryStack.Children.Add(categoryIcon);
                categoryStack.Children.Add(categoryTitle);
                categoryButton.Content = categoryStack;

                // Container for child pages
                var childrenContainer = new StackPanel
                {
                    Margin = new Thickness(20, 0, 0, 0),
                    IsVisible = true // Start expanded
                };

                // Add pages in this category
                foreach (var page in categoryPages)
                {
                    var pageButton = new Button
                    {
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Left,
                        Padding = new Thickness(12, 10),
                        Margin = new Thickness(0, 0, 0, 4),
                        Background = Brushes.Transparent,
                        BorderThickness = new Thickness(0),
                        Tag = page.Id
                    };

                    var pageStack = new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal,
                        Spacing = 10
                    };

                    var pageIcon = new TextBlock
                    {
                        Text = page.Icon,
                        FontFamily = new FontFamily("avares://OptiscalerClient/assets/FluentSystemIcons-Regular.ttf#FluentSystemIcons-Regular"),
                        FontSize = 16,
                        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                        Foreground = this.FindResource("BrTextSecondary") as IBrush
                    };

                    var pageTitle = new TextBlock
                    {
                        Text = string.IsNullOrEmpty(page.TitleKey) ? page.Title : GetResourceString(page.TitleKey, page.Title),
                        FontSize = 14,
                        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                        Foreground = this.FindResource("BrTextSecondary") as IBrush
                    };

                    pageStack.Children.Add(pageIcon);
                    pageStack.Children.Add(pageTitle);
                    pageButton.Content = pageStack;
                    pageButton.Click += (s, e) => LoadHelpPage(page.Id);

                    childrenContainer.Children.Add(pageButton);
                }

                // Toggle expand/collapse on category button click
                categoryButton.Click += (s, e) =>
                {
                    childrenContainer.IsVisible = !childrenContainer.IsVisible;
                    expandIcon.Text = childrenContainer.IsVisible ? "\uF2A3" : "\uF2B6"; // ChevronDown : ChevronUp
                };

                categoryContainer.Children.Add(categoryButton);
                categoryContainer.Children.Add(childrenContainer);
                sidebar.Children.Add(categoryContainer);
        }

    }
}