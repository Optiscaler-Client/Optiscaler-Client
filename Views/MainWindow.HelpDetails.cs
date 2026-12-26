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
        /// <summary>
        /// Checks only the app's own version against GitHub releases (not OptiScaler/component
        /// versions, which live under Settings' Local cache & Default version management). No
        /// self-update: shows the same UpdateAvailableWindow modal as the automatic startup
        /// check, which only points the user at the GitHub releases page - see AppUpdateService
        /// for why in-place self-replacing was dropped. When an update is found, persists
        /// LastNotifiedUpdateVersion (same field the automatic check writes) so the "vX available"
        /// badge next to the version in this page keeps showing after the modal closes, then
        /// calls PopulateHelpContent() to render it immediately - safe to do here, unlike mid-flow,
        /// because the modal has already closed and nothing after this touches triggerButton
        /// again, so orphaning it by rebuilding the page is harmless (the fresh button PopulateHelpContent
        /// creates already starts in the correct default state).
        /// </summary>
        private async Task CheckForAppUpdatesAsync(Button triggerButton)
        {
            triggerButton.IsEnabled = false;
            var originalContent = triggerButton.Content;
            triggerButton.Content = GetResourceString("TxtCheckingUpdates", "Checking for updates…");

            try
            {
                var appUpdateService = _viewServices.CreateAppUpdateService();
                bool hasUpdate = await appUpdateService.CheckForAppUpdateAsync();

                if (hasUpdate && !string.IsNullOrEmpty(appUpdateService.LatestVersion))
                {
                    var popup = new UpdateAvailableWindow(this, appUpdateService.LatestVersion);
                    await popup.ShowDialog(this);

                    var config = _componentService.Config;
                    config.LastNotifiedUpdateVersion = appUpdateService.LatestVersion;
                    config.UpdateNotificationDismissed = true;
                    _componentService.SaveConfiguration();

                    PopulateHelpContent();
                    return;
                }
                else if (appUpdateService.IsError)
                {
                    var errorMsg = GetResourceString("TxtUpdateCheckError", "There was a problem checking for updates. Please try again later.");
                    await new ConfirmDialog(this, GetResourceString("TxtUpdateError", "Update Error"), errorMsg).ShowDialog<object>(this);
                }
                else
                {
                    var noUpdateMsg = GetResourceString("TxtNoUpdateFound", "The application is already up to date.");
                    await new ConfirmDialog(this, GetResourceString("TxtUpdateAvailableTitle", "Update Available"), noUpdateMsg).ShowDialog<object>(this);
                }
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[AppUpdate] Fatal exception: {ex.Message}");
                var errorTitle = GetResourceString("TxtUpdateError", "Update Error");
                await new ConfirmDialog(this, errorTitle,
                    UserErrorFormatter.Format(GetResourceString("TxtErrorPrefixFormat", "Error: {0}"), ex)).ShowDialog<object>(this);
            }

            triggerButton.Content = originalContent;
            triggerButton.IsEnabled = true;
        }

        private void RenderVersionManagementInfo(StackPanel container, HelpSection section)
        {
            var title = new TextBlock
            {
                Text = string.IsNullOrEmpty(section.TitleKey)
                    ? GetResourceString("TxtVersionMgmtInfoTitle", "Version Management")
                    : GetResourceString(section.TitleKey, string.IsNullOrWhiteSpace(section.Title) ? "Version Management" : section.Title),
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

            var infoStack = new StackPanel { Spacing = 8 };

            infoStack.Children.Add(new TextBlock
            {
                Text = GetResourceString("TxtVersionMgmtInfoDesc", "OptiScaler, OptiPatcher, FSR 4 Swap, Fakenvapi and NukemFG versions can be managed from the Local cache & Default version management section in Settings."),
                Foreground = this.FindResource("BrTextSecondary") as IBrush,
                TextWrapping = TextWrapping.Wrap,
                FontSize = 13
            });

            var githubBtn = new Button
            {
                Content = GetResourceString("TxtGithubBtn", "GitHub Repository"),
                Padding = new Thickness(16, 8),
                Margin = new Thickness(0, 8, 0, 0)
            };
            githubBtn.Classes.Add("BtnBase");
            githubBtn.Click += BtnGithub_Click;

            infoStack.Children.Add(githubBtn);

            border.Child = infoStack;

            container.Children.Add(title);
            container.Children.Add(border);
        }

        private void RenderSystemInfo(StackPanel container, HelpSection section)
        {
            try
            {
                var title = new TextBlock
                {
                    Text = string.IsNullOrEmpty(section.TitleKey)
                        ? (string.IsNullOrWhiteSpace(section.Title) ? GetResourceString("TxtHelpSystemTitle", "System") : section.Title)
                        : GetResourceString(section.TitleKey, string.IsNullOrWhiteSpace(section.Title) ? GetResourceString("TxtHelpSystemTitle", "System") : section.Title),
                    FontSize = 18,
                    FontWeight = FontWeight.SemiBold,
                    Margin = new Thickness(0, 0, 0, 12),
                    Foreground = this.FindResource("BrTextPrimary") as IBrush
                };

                var border = new Border
                {
                    Padding = new Thickness(16, 12),
                    Margin = new Thickness(0, 0, 0, 24),
                    BorderThickness = new Thickness(1),
                    Background = this.FindResource("BrBgSurface") as IBrush,
                    BorderBrush = this.FindResource("BrBorderSubtle") as IBrush,
                    CornerRadius = (CornerRadius)(this.FindResource("RadiusMedium") ?? new CornerRadius(8))
                };

                var stack = new StackPanel();

                var osName = GetFriendlyOperatingSystemName();
                stack.Children.Add(CreateResourceRow(GetResourceString("TxtHelpSystemOs", "Operating System"), osName, false, false));
                stack.Children.Add(CreateResourceRow(GetResourceString("TxtHelpSystemArchitecture", "Architecture"), RuntimeInformation.OSArchitecture.ToString(), false, false));
                stack.Children.Add(CreateResourceRow(GetResourceString("TxtHelpSystemMachine", "Machine"), Environment.MachineName, false, false));

                var gpuInfo = GetHelpGpuInfo();
                stack.Children.Add(CreateResourceRow(GetResourceString("TxtGPU", "GPU"), gpuInfo.DisplayName, false, true));

                border.Child = stack;
                container.Children.Add(title);
                container.Children.Add(border);
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[Help] RenderSystemInfo failed: {ex.Message}");
            }
        }

        private (string DisplayName, bool IsLast) GetHelpGpuInfo()
        {
            try
            {
                if (_gpuService == null || _componentService == null)
                    return (GetResourceString("TxtHelpSystemNotAvailable", "Not available"), true);

                GpuInfo? gpu = _lastDetectedGpu;

                if (gpu == null)
                {
                    try
                    {
                        var allGpus = _gpuService.DetectGPUs();

                        if (allGpus != null && allGpus.Length > 0)
                        {
                            var defaultGpuId = _componentService.Config?.DefaultGpuId;
                            gpu = GpuSelectionHelper.GetPreferredGpu(_gpuService, defaultGpuId)
                                  ?? allGpus.FirstOrDefault();
                        }
                    }
                    catch (Exception innerEx)
                    {
                        DebugWindow.Log($"[Help] GPU detection failed: {innerEx.Message}");
                    }

                    _lastDetectedGpu = gpu;
                }

                if (gpu == null)
                    return (GetResourceString("TxtHelpSystemNotDetected", "Not detected"), true);

                var gpuName = string.IsNullOrWhiteSpace(gpu.Name) ? GetResourceString("TxtHelpSystemUnknownGpu", "Unknown GPU") : gpu.Name;
                var vram = string.IsNullOrWhiteSpace(gpu.VideoMemoryGB)
                    ? string.Empty
                    : string.Format(GetResourceString("TxtHelpSystemVramFormat", " ({0} VRAM)"), gpu.VideoMemoryGB);
                return ($"{gpuName}{vram}", true);
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[Help] GetHelpGpuInfo failed: {ex.Message}");
                return (GetResourceString("TxtHelpSystemDetectionFailed", "Detection failed"), true);
            }
        }

        private string GetFriendlyOperatingSystemName()
        {
            try
            {
                if (!_platform.IsWindows())
                    return RuntimeInformation.OSDescription;

#pragma warning disable CA1416 // Reached only when IPlatformCapabilities reports Windows.
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                if (key == null)
                    return RuntimeInformation.OSDescription;

                var productName = key.GetValue("ProductName")?.ToString();
                var displayVersion = key.GetValue("DisplayVersion")?.ToString();
                var releaseId = key.GetValue("ReleaseId")?.ToString();
                var currentBuild = key.GetValue("CurrentBuild")?.ToString()
                                  ?? key.GetValue("CurrentBuildNumber")?.ToString();
                var ubrValue = key.GetValue("UBR")?.ToString();

                var versionPart = !string.IsNullOrWhiteSpace(displayVersion)
                    ? displayVersion
                    : releaseId;

                var buildPart = string.Empty;
                if (!string.IsNullOrWhiteSpace(currentBuild))
                {
                    buildPart = !string.IsNullOrWhiteSpace(ubrValue)
                        ? string.Format(GetResourceString("TxtHelpSystemBuildRevisionFormat", "Build {0}.{1}"), currentBuild, ubrValue)
                        : string.Format(GetResourceString("TxtHelpSystemBuildFormat", "Build {0}"), currentBuild);
                }

                var name = NormalizeWindowsProductName(productName, currentBuild);

                if (!string.IsNullOrWhiteSpace(versionPart) && !string.IsNullOrWhiteSpace(buildPart))
                    return $"{name} {versionPart} ({buildPart})";
                if (!string.IsNullOrWhiteSpace(versionPart))
                    return $"{name} {versionPart}";
                if (!string.IsNullOrWhiteSpace(buildPart))
                    return $"{name} ({buildPart})";
                return name;
#pragma warning restore CA1416
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[Help] GetFriendlyOperatingSystemName failed: {ex.Message}");
                return RuntimeInformation.OSDescription;
            }
        }

        private static string NormalizeWindowsProductName(string? productName, string? currentBuild)
        {
            var name = string.IsNullOrWhiteSpace(productName) ? "Windows" : productName;

            if (!int.TryParse(currentBuild, out var buildNumber))
                return name;

            if (buildNumber >= 22000 && name.Contains("Windows 10", StringComparison.OrdinalIgnoreCase))
            {
                return name.Replace("Windows 10", "Windows 11", StringComparison.OrdinalIgnoreCase);
            }

            return name;
        }

        private Grid CreateResourceRow(string label, string version, bool showUpdateBadge, bool isLast,
            string? buttonName = null, EventHandler<RoutedEventArgs>? buttonClick = null, string? buttonText = null)
        {
            var grid = new Grid { Margin = new Thickness(0, 0, 0, isLast ? 0 : 12) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var labelBlock = new TextBlock
            {
                Text = label,
                FontWeight = FontWeight.SemiBold,
                FontSize = 15,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Foreground = this.FindResource("BrTextPrimary") as IBrush
            };

            var rightStack = new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };

            if (buttonClick != null)
            {
                var btn = new Button
                {
                    Content = buttonText ?? GetResourceString("TxtCheckUpdatesBtn", "Check Updates"),
                    Padding = new Thickness(10, 4),
                    Margin = new Thickness(0, 0, 12, 0),
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
                };
                if (!string.IsNullOrEmpty(buttonName)) btn.Name = buttonName;
                btn.Classes.Add("BtnBase");
                btn.Click += buttonClick;
                rightStack.Children.Add(btn);
            }

            if (showUpdateBadge)
            {
                var badge = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#2A1F4A")),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(8, 4),
                    Margin = new Thickness(0, 0, 12, 0),
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                    IsVisible = _componentService.IsOptiScalerUpdateAvailable
                };
                badge.BorderBrush = this.FindResource("BrAccent") as IBrush;

                var badgeText = new TextBlock
                {
                    Text = GetResourceString("TxtUpdateAvail", "Update Available"),
                    FontSize = 11,
                    Foreground = this.FindResource("BrAccent") as IBrush
                };
                badge.Child = badgeText;
                rightStack.Children.Add(badge);
            }

            var versionBlock = new TextBlock
            {
                Text = version,
                FontWeight = FontWeight.Bold,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                MinWidth = buttonClick != null ? 80 : 0,
                TextAlignment = buttonClick != null ? TextAlignment.Right : TextAlignment.Left,
                Foreground = this.FindResource("BrAccent") as IBrush
            };
            rightStack.Children.Add(versionBlock);

            Grid.SetColumn(labelBlock, 0);
            Grid.SetColumn(rightStack, 1);
            grid.Children.Add(labelBlock);
            grid.Children.Add(rightStack);

            return grid;
        }

        private void RenderFeedback(StackPanel container, HelpSection section)
        {
            var title = new TextBlock
            {
                Text = string.IsNullOrEmpty(section.TitleKey)
                    ? GetResourceString("TxtFeedbackTitle", "Feedback")
                    : GetResourceString(section.TitleKey, string.IsNullOrWhiteSpace(section.Title) ? "Feedback" : section.Title),
                FontSize = 18,
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 0, 0, 12),
                Foreground = this.FindResource("BrTextPrimary") as IBrush
            };

            var border = new Border
            {
                Padding = new Thickness(16, 12),
                Margin = new Thickness(0, 0, 0, 24),
                BorderThickness = new Thickness(1),
                Background = this.FindResource("BrBgCard") as IBrush,
                BorderBrush = this.FindResource("BrBorderSubtle") as IBrush,
                CornerRadius = (CornerRadius)(this.FindResource("RadiusMedium") ?? new CornerRadius(8))
            };

            var stack = new StackPanel();

            var feedbackItems = new[]
            {
                GetResourceString("TxtFeedbackDesc", "We'd love to hear from you!"),
                GetResourceString("TxtFeedbackBugs", "• Report bugs and issues"),
                GetResourceString("TxtFeedbackFeatures", "• Suggest new features"),
                GetResourceString("TxtFeedbackImprovements", "• Share improvement ideas"),
                GetResourceString("TxtFeedbackSystem", "• Help us improve the system")
            };

            for (int i = 0; i < feedbackItems.Length; i++)
            {
                var text = new TextBlock
                {
                    Text = feedbackItems[i],
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, i == feedbackItems.Length - 1 ? 0 : (i == 0 ? 12 : 8)),
                    Foreground = this.FindResource("BrTextSecondary") as IBrush,
                    FontSize = (double)(this.FindResource("FontSizeBody") ?? 14.0)
                };
                stack.Children.Add(text);
            }

            border.Child = stack;
            container.Children.Add(title);
            container.Children.Add(border);
        }

        private void RenderDonate(StackPanel container, HelpSection section)
        {
            var title = new TextBlock
            {
                Text = string.IsNullOrEmpty(section.TitleKey)
                    ? GetResourceString("TxtDonateTitle", "Support Development")
                    : GetResourceString(section.TitleKey, string.IsNullOrWhiteSpace(section.Title) ? "Support Development" : section.Title),
                FontSize = 18,
                FontWeight = FontWeight.SemiBold,
                Margin = new Thickness(0, 0, 0, 12),
                Foreground = this.FindResource("BrTextPrimary") as IBrush
            };

            var border = new Border
            {
                Padding = new Thickness(16, 12),
                Margin = new Thickness(0, 0, 0, 40),
                BorderThickness = new Thickness(1),
                Background = this.FindResource("BrBgCard") as IBrush,
                BorderBrush = this.FindResource("BrBorderSubtle") as IBrush,
                CornerRadius = (CornerRadius)(this.FindResource("RadiusMedium") ?? new CornerRadius(8))
            };

            var stack = new StackPanel();

            var desc = new TextBlock
            {
                Text = GetResourceString("TxtDonateDesc", "OptiScaler Client is free and developed in my spare time. If it saved you some time, consider supporting its development on Ko-fi. It's entirely optional and never required to use the app."),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12),
                Foreground = this.FindResource("BrTextSecondary") as IBrush,
                FontSize = (double)(this.FindResource("FontSizeBody") ?? 14.0)
            };

            var kofiBtn = new Button
            {
                Content = GetResourceString("TxtDonateKofiBtn", "Support on Ko-fi"),
                Padding = new Thickness(16, 8),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left
            };
            kofiBtn.Classes.Add("BtnBase");
            kofiBtn.Click += BtnKofi_Click;

            stack.Children.Add(desc);
            stack.Children.Add(kofiBtn);

            border.Child = stack;
            container.Children.Add(title);
            container.Children.Add(border);
        }

        private async void BtnKofi_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "https://ko-fi.com/agustinm28",
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                        UserErrorFormatter.Format(GetResourceString("TxtErrorOpenBrowserFormat", "Could not open browser: {0}"), ex))
                        .ShowDialog<object>(this);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnKofi_Click));
            }
        }

        private void RenderTextSection(StackPanel container, HelpSection section)
        {
            if (!string.IsNullOrEmpty(section.Title))
            {
                var title = new TextBlock
                {
                    Text = string.IsNullOrEmpty(section.TitleKey) ? section.Title : GetResourceString(section.TitleKey, section.Title),
                    FontSize = GetFontSize(18, section.FontSize),
                    FontWeight = FontWeight.SemiBold,
                    Margin = new Thickness(0, 0, 0, 12),
                    Foreground = this.FindResource("BrTextPrimary") as IBrush
                };
                container.Children.Add(title);
            }

            if (!string.IsNullOrEmpty(section.Content))
            {
                var content = new TextBlock
                {
                    Text = string.IsNullOrEmpty(section.ContentKey) ? section.Content : GetResourceString(section.ContentKey, section.Content),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 24),
                    Foreground = this.FindResource("BrTextSecondary") as IBrush,
                    FontSize = GetFontSize((double)(this.FindResource("FontSizeBody") ?? 14.0), section.FontSize)
                };
                container.Children.Add(content);
            }
        }

        private void RenderListSection(StackPanel container, HelpSection section)
        {
            if (!string.IsNullOrEmpty(section.Title))
            {
                var title = new TextBlock
                {
                    Text = string.IsNullOrEmpty(section.TitleKey) ? section.Title : GetResourceString(section.TitleKey, section.Title),
                    FontSize = GetFontSize(16, section.FontSize),
                    FontWeight = FontWeight.SemiBold,
                    Margin = new Thickness(0, 0, 0, 12),
                    Foreground = this.FindResource("BrTextPrimary") as IBrush
                };
                container.Children.Add(title);
            }

            if (section.Items != null)
            {
                foreach (var item in section.Items)
                {
                    // Check if it's a bullet point item (standalone, not inside a card)
                    if (item.Type == "bullet-point")
                    {
                        AppendHelpBullet(container, item, new Thickness(24, 2, 0, 8), 14,
                            GetFontSize((double)(this.FindResource("FontSizeBody") ?? 14.0)));
                    }
                    else
                    {
                        // Regular card item (can have sub-items)
                        var itemBorder = new Border
                        {
                            Padding = new Thickness(16, 12),
                            Margin = new Thickness(0, 0, 0, 12),
                            BorderThickness = new Thickness(1),
                            Background = this.FindResource("BrBgSurface") as IBrush,
                            BorderBrush = this.FindResource("BrBorderSubtle") as IBrush,
                            CornerRadius = (CornerRadius)(this.FindResource("RadiusMedium") ?? new CornerRadius(8))
                        };

                        var itemStack = new StackPanel();

                        var label = new TextBlock
                        {
                            Text = string.IsNullOrEmpty(item.LabelKey) ? item.Label : GetResourceString(item.LabelKey, item.Label),
                            FontWeight = FontWeight.SemiBold,
                            FontSize = GetFontSize(14, item.FontSize),
                            Margin = new Thickness(0, 0, 0, 6),
                            Foreground = this.FindResource("BrTextPrimary") as IBrush
                        };

                        var text = new TextBlock
                        {
                            Text = string.IsNullOrEmpty(item.TextKey) ? item.Text : GetResourceString(item.TextKey, item.Text),
                            TextWrapping = TextWrapping.Wrap,
                            Foreground = this.FindResource("BrTextSecondary") as IBrush,
                            FontSize = GetFontSize((double)(this.FindResource("FontSizeBody") ?? 14.0), item.FontSize)
                        };

                        itemStack.Children.Add(label);
                        itemStack.Children.Add(text);

                        // Optional external link (e.g. wiki/compatibility list)
                        if (!string.IsNullOrEmpty(item.Link))
                        {
                            var linkUrl = item.Link;
                            var linkText = string.IsNullOrEmpty(item.LinkLabelKey)
                                ? (item.LinkLabel ?? linkUrl)
                                : GetResourceString(item.LinkLabelKey, item.LinkLabel ?? linkUrl);

                            var linkButton = new Button
                            {
                                Content = linkText,
                                Classes = { "Link" },
                                Background = Brushes.Transparent,
                                BorderThickness = new Thickness(0),
                                Padding = new Thickness(0),
                                Margin = new Thickness(0, 8, 0, 0),
                                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
                                FontSize = GetFontSize((double)(this.FindResource("FontSizeBody") ?? 14.0), item.FontSize),
                                Foreground = this.FindResource("BrAccent") as IBrush,
                                Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand)
                            };
                            linkButton.Click += (s, e) =>
                            {
                                try
                                {
                                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                                    {
                                        FileName = linkUrl,
                                        UseShellExecute = true
                                    });
                                }
                                catch (Exception ex)
                                {
                                    DebugWindow.Log($"[Help] Could not open link '{linkUrl}': {ex.Message}");
                                }
                            };

                            itemStack.Children.Add(linkButton);
                        }

                        // Add sub-items (bullet points) if they exist
                        if (item.Items != null)
                        {
                            var bulletContainer = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };

                            foreach (var subItem in item.Items)
                            {
                                AppendHelpBullet(bulletContainer, subItem, new Thickness(0, 2, 0, 4), 13, 12);
                            }

                            itemStack.Children.Add(bulletContainer);
                        }

                        itemBorder.Child = itemStack;
                        container.Children.Add(itemBorder);
                    }
                }
            }

            var spacer = new Border { Height = 16 };
            container.Children.Add(spacer);
        }

        private async void BtnUpdateFakenvapi_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                var btnUpdateFakenvapi = this.FindControl<Button>("BtnUpdateFakenvapi");
                if (btnUpdateFakenvapi == null) return;

                btnUpdateFakenvapi.IsEnabled = false;
                var originalContent = btnUpdateFakenvapi.Content;
                btnUpdateFakenvapi.Content = GetResourceString("TxtFakenvapiChecking", "Checking...");
                try
                {
                    await _componentService.CheckForUpdatesAsync();

                    if (_componentService.IsFakenvapiUpdateAvailable || string.IsNullOrEmpty(_componentService.FakenvapiVersion))
                    {
                        btnUpdateFakenvapi.Content = GetResourceString("TxtFakenvapiDownloading", "Downloading...");
                        await _componentService.DownloadAndExtractFakenvapiAsync();
                        await new ConfirmDialog(this,
                            GetResourceString("TxtSuccessTitle", "Success"),
                            GetResourceString("TxtFakenvapiDownloaded", "Fakenvapi downloaded successfully.")).ShowDialog<object>(this);
                        PopulateHelpContent();
                    }
                    else
                    {
                        await new ConfirmDialog(this,
                            GetResourceString("TxtUpToDateTitle", "Up to date"),
                            GetResourceString("TxtFakenvapiUpToDate", "You already have the latest version of Fakenvapi.")).ShowDialog<object>(this);
                    }
                }
                catch (Exception ex)
                {
                    await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                        UserErrorFormatter.Format(GetResourceString("TxtFakenvapiUpdateErrorFormat", "Error updating Fakenvapi: {0}"), ex))
                        .ShowDialog<object>(this);
                }
                finally
                {
                    btnUpdateFakenvapi.Content = originalContent;
                    btnUpdateFakenvapi.IsEnabled = true;
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnUpdateFakenvapi_Click));
            }
        }

        private async void BtnUpdateNukemFG_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    bool isUpdate = _componentService.IsNukemFGInstalled;
                    DebugWindow.Log($"[NukemFG] Starting manual {(isUpdate ? "update" : "install")}");

                    bool result = await _componentService.ProvideNukemFGManuallyAsync(isUpdate);

                    if (result)
                    {
                        DebugWindow.Log("[NukemFG] Manual process completed successfully.");
                        PopulateHelpContent();
                    }
                    else
                    {
                        DebugWindow.Log("[NukemFG] Manual process cancelled or failed.");
                    }
                }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[NukemFG] Error: {ex.Message}");
                    await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                        UserErrorFormatter.Format(GetResourceString("TxtNukemFGInstallErrorFormat", "Error installing NukemFG: {0}"), ex))
                        .ShowDialog<object>(this);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnUpdateNukemFG_Click));
            }
        }

        private async void BtnGithub_Click(object? sender, RoutedEventArgs e)
        {
            try
            {
                try
                {
                    var repoOwner = _componentService.Config.App.RepoOwner ?? "Optiscaler-Client";
                    var repoName = _componentService.Config.App.RepoName ?? "Optiscaler-Client";
                    var url = $"https://github.com/{repoOwner}/{repoName}";

                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = url,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    await new ConfirmDialog(this, GetResourceString("TxtError", "Error"),
                        UserErrorFormatter.Format(GetResourceString("TxtErrorOpenBrowserFormat", "Could not open browser: {0}"), ex))
                        .ShowDialog<object>(this);
                }
            }
            catch (Exception handlerException)
            {
                SafeFireAndForget.Report(handlerException, context: nameof(BtnGithub_Click));
            }
        }

        private bool LoadSavedGames(CancellationToken cancellationToken)
        {
            var savedGames = _persistenceService.LoadGames();
            // Honour persisted display order on startup
            _allGames = savedGames.OrderBy(g => g.DisplayOrder).ToList();
            // Normalise DisplayOrder so it's 0-based and gapless
            for (int i = 0; i < _allGames.Count; i++) _allGames[i].DisplayOrder = i;

            // Check if Covers folder exists and whether it contains any cover images
            var coversDir = System.IO.Path.Combine(AppPaths.GetAppDataRoot(), "Covers");
            bool hasCoversFolder = Directory.Exists(coversDir);
            bool coversFolderMissingOrEmpty = !hasCoversFolder ||
                !Directory.EnumerateFiles(coversDir).Any(f =>
                    f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                    f.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                    f.EndsWith(".webp", StringComparison.OrdinalIgnoreCase));

            if (coversFolderMissingOrEmpty && _allGames.Count > 0)
            {
                DebugWindow.Log($"[MainWindow] Covers folder is missing or empty (folder exists: {hasCoversFolder}). Scanned games will be checked for missing covers.");
            }

            // Clear broken cover paths pointing to non-existent local files
            foreach (var game in _allGames)
            {
                if (!string.IsNullOrEmpty(game.CoverImageUrl) &&
                    !game.CoverImageUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase) &&
                    !File.Exists(game.CoverImageUrl))
                {
                    game.CoverImageUrl = null;
                }
            }

            // Migrate legacy in-folder backups to external store (idempotent, guarded by version check)
            try
            {
                var migrationService = _viewServices.CreateStartupMigrationService();
                migrationService.RunIfNeeded(_allGames);
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[MainWindow] Startup migration error (non-fatal): {ex.Message}");
            }

            ApplyFilter(_txtSearch?.Text);
            SafeFireAndForget.Run(() => ResolveGameIconsAsync(_allGames.ToList()), context: nameof(LoadSavedGames));

            if (savedGames.Count > 0)
            {
                SafeFireAndForget.Run(() => RunStartupCoverAnalysisAsync(savedGames, coversFolderMissingOrEmpty, cancellationToken), context: nameof(LoadSavedGames));
            }

            return savedGames.Count > 0;
        }
        private void AppendHelpBullet(StackPanel container, HelpContentItem item, Thickness margin, int bulletFontSize, double textFontSize)
        {
            var bulletGrid = new Grid { Margin = margin };
            bulletGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bulletGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var bullet = new TextBlock
            {
                Text = "•",
                FontWeight = FontWeight.Bold,
                FontSize = GetFontSize(bulletFontSize, item.FontSize),
                Foreground = this.FindResource("BrAccent") as IBrush,
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top
            };

            // Use SelectableTextBlock with Inlines for mixed formatting
            var bulletText = new SelectableTextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Foreground = this.FindResource("BrTextSecondary") as IBrush,
                FontSize = GetFontSize(textFontSize, item.FontSize),
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top
            };

            if (!string.IsNullOrEmpty(item.Title))
            {
                // Add bold title
                var titleRun = new Avalonia.Controls.Documents.Run($"{(string.IsNullOrEmpty(item.TitleKey) ? item.Title : GetResourceString(item.TitleKey, item.Title))}: ")
                {
                    FontWeight = FontWeight.Bold,
                    Foreground = this.FindResource("BrTextPrimary") as IBrush
                };
                if (bulletText.Inlines != null)
                    bulletText.Inlines.Add(titleRun);

                // Add regular text
                var textRun = new Avalonia.Controls.Documents.Run(string.IsNullOrEmpty(item.TextKey) ? item.Text : GetResourceString(item.TextKey, item.Text));
                if (bulletText.Inlines != null)
                    bulletText.Inlines.Add(textRun);
            }
            else
            {
                bulletText.Text = string.IsNullOrEmpty(item.TextKey) ? item.Text : GetResourceString(item.TextKey, item.Text);
            }

            Grid.SetColumn(bullet, 0);
            Grid.SetColumn(bulletText, 1);
            bulletGrid.Children.Add(bullet);
            bulletGrid.Children.Add(bulletText);

            container.Children.Add(bulletGrid);
        }

        private Task RunStartupCoverAnalysisAsync(List<Game> savedGames, bool coversFolderMissingOrEmpty, CancellationToken cancellationToken)
        {
            return Task.Run(async () =>
            {
                try
                {
                    GameAnalyzerService.LoadCacheFromDisk();
                    using var coverSemaphore = new SemaphoreSlim(6, 6);
                    var coverTasks = new List<Task>();
                    var analyzedCount = 0;

                    var gamesNeedingCovers = savedGames.Where(game =>
                    {
                        var needsCover = string.IsNullOrEmpty(game.CoverImageUrl) ||
                                        GameMetadataService.IsIconCover(game.CoverImageUrl) ||
                                        game.CoverImageUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase) ||
                                        !File.Exists(game.CoverImageUrl);

                        if (!needsCover) return false;

                        // If user wiped the Covers folder, retry all games needing covers
                        if (coversFolderMissingOrEmpty) return true;

                        // On normal startup, skip games that already failed previously and have a sentinel
                        var key = !string.IsNullOrEmpty(game.AppId) ? game.AppId : game.Name;
                        // (unless the exe-icon fallback hasn't run for it yet — that needs no network)
                        if (!string.IsNullOrEmpty(key) && _metadataService.HasSentinel(key) &&
                            (GameMetadataService.IsIconCover(game.CoverImageUrl) || _metadataService.HasNoIconMarker(key)))
                        {
                            return false;
                        }

                        return true;
                    }).Select(g => g.InstallPath).ToHashSet(StringComparer.OrdinalIgnoreCase);

                    int totalCovers = gamesNeedingCovers.Count;
                    int completedCovers = 0;
                    string fetchingCoversFormat = GetResourceString("TxtFetchingCoversFormat", "Fetching covers: {0}/{1}...");

                    DebugWindow.Log($"[MainWindow] Startup cover check: {totalCovers} game(s) need covers.");

                    if (totalCovers > 0)
                    {
                        ShowToast(string.Format(fetchingCoversFormat, 0, totalCovers),
                                  showProgress: true, progressPercent: 0);
                    }

                    foreach (var game in savedGames)
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            if (totalCovers > 0) Dispatcher.UIThread.Post(HideToast);
                            return;
                        }

                        try { _analyzerService.AnalyzeGame(game); }
                        catch (Exception ex) { DebugWindow.Log($"[MainWindow] AnalyzeGame failed for {game.Name}: {ex.Message}"); }

                        if (gamesNeedingCovers.Contains(game.InstallPath))
                        {
                            var appIdKey = !string.IsNullOrEmpty(game.AppId) ? game.AppId :
                                         !string.IsNullOrEmpty(game.Name) ? game.Name : Guid.NewGuid().ToString();

                            // Only delete sentinel if the whole covers folder was wiped or missing
                            if (coversFolderMissingOrEmpty)
                            {
                                _metadataService.DeleteSentinel(appIdKey);
                            }

                            await coverSemaphore.WaitAsync(cancellationToken);
                            coverTasks.Add(Task.Run(async () =>
                            {
                                try
                                {
                                    var folderName = !string.IsNullOrWhiteSpace(game.InstallPath)
                                        ? System.IO.Path.GetFileName(game.InstallPath.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar))
                                        : null;
                                    var newCover = await _metadataService.FetchAndCacheCoverImageAsync(game.Name, appIdKey, fallbackName: folderName, game: game);
                                    if (!string.IsNullOrEmpty(newCover))
                                    {
                                        game.CoverImageUrl = newCover;
                                    }
                                }
                                catch (Exception ex)
                                {
                                    DebugWindow.Log($"[MainWindow] Cover fetch failed for {game.Name}: {ex.Message}");
                                }
                                finally
                                {
                                    coverSemaphore.Release();
                                    var done = System.Threading.Interlocked.Increment(ref completedCovers);
                                    var pct = (double)done / totalCovers * 100.0;
                                    var msg = string.Format(fetchingCoversFormat, done, totalCovers);
                                    Dispatcher.UIThread.Post(() =>
                                    {
                                        UpdateToastProgress(msg, pct);
                                    });
                                }
                            }, cancellationToken));
                        }

                        analyzedCount++;
                        if (analyzedCount % 4 == 0)
                        {
                            await Task.Delay(1, cancellationToken);
                        }
                    }

                    try
                    {
                        await Task.WhenAll(coverTasks);
                    }
                    catch (OperationCanceledException)
                    {
                        if (totalCovers > 0) Dispatcher.UIThread.Post(HideToast);
                        return;
                    }

                    if (cancellationToken.IsCancellationRequested)
                    {
                        if (totalCovers > 0) Dispatcher.UIThread.Post(HideToast);
                        return;
                    }

                    Dispatcher.UIThread.Post(() =>
                    {
                        if (cancellationToken.IsCancellationRequested) return;

                        if (totalCovers > 0)
                        {
                            HideToast();
                        }
                        RefreshGameLists();
                        _persistenceService.SaveGames(savedGames);

                        bool hasApiKey = !string.IsNullOrWhiteSpace(_componentService.Config.SteamGridDBApiKey);
                        var stillMissing = savedGames.Count(g => string.IsNullOrEmpty(g.CoverImageUrl) || GameMetadataService.IsIconCover(g.CoverImageUrl) || !File.Exists(g.CoverImageUrl));

                        if (totalCovers > 0 && !hasApiKey && stillMissing > 0)
                        {
                            ShowToast(GetResourceString("TxtMissingCoversConfigureApiKeyToast", "Missing covers: configure a SteamGridDB API key in Settings."));
                            SafeFireAndForget.Run(() => HideToastAfterAsync(6500), context: nameof(RunStartupCoverAnalysisAsync));
                        }
                    });
                }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[MainWindow] Startup cover task error: {ex}");
                }
            }, cancellationToken);
        }

    }
}
