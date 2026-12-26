using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Helpers;
using OptiscalerClient.Views.Presentation;

namespace OptiscalerClient.Views;

public partial class BulkInstallWindow
{
    private void CmbProfile_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingProfiles) return;
        if (sender is not ComboBox cmbProfile) return;
        if (cmbProfile.SelectedItem is not ComboBoxItem item) return;

        if (item.Tag is OptiScalerProfile profile)
        {
            _lastSelectedProfileName = profile.Name;
            return;
        }

        if (item.Tag is string tag && tag == NewProfileTag)
        {
            var profiles = _profileService.GetAllProfiles();
            var fallbackName = _lastSelectedProfileName ?? _profileService.GetDefaultProfile()?.Name;
            var fallbackIndex = profiles.FindIndex(p => p.Name == fallbackName);

            _isUpdatingProfiles = true;
            cmbProfile.SelectedIndex = fallbackIndex >= 0 ? fallbackIndex : 0;
            _isUpdatingProfiles = false;

            this.Close();
            if (_ownerWindow is MainWindow mainWindow)
                mainWindow.NavigateToProfiles();
        }
    }

    private async void BtnFrameGeneration_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            try
            {
                var targetGames = _gameItems
                    .Where(item => item.CanInstall && item.IsSelected)
                    .Select(item => item.Game)
                    .ToList();
                if (targetGames.Count == 0)
                {
                    targetGames = _gameItems
                        .Where(item => item.CanInstall)
                        .Select(item => item.Game)
                        .ToList();
                }
                if (targetGames.Count == 0) return;

                var gpu = GpuSelectionHelper.GetPreferredGpu(_gpuService, _componentService.Config.DefaultGpuId);
                var capabilities = await GetCapabilitiesAsync(targetGames, gpu);
                var sharedCapabilities = BuildSharedFrameGenerationCapabilities(capabilities);

                var dialog = new FrameGenerationSettingsWindow(this, sharedCapabilities, _frameGenerationSettings, gpu);
                var settings = await dialog.ShowDialog<GameFrameGenerationSettings?>(this);
                if (settings == null) return;

                _frameGenerationSettings = settings;
                UpdateFrameGenerationSummary();
            }
            catch (Exception ex)
            {
                await new ConfirmDialog(this, GetResourceString("TxtFrameGeneration", "Frame Generation"),
                    UserErrorFormatter.Format(GetResourceString("TxtBulkFrameGenErrorFormat",
                        "Could not configure frame generation:\n{0}"), ex)).ShowDialog<object>(this);
            }
        }
        catch (Exception handlerException)
        {
            SafeFireAndForget.Report(handlerException, context: nameof(BtnFrameGeneration_Click));
        }
    }

    /// <summary>
    /// Detects FG capabilities for every given game, reusing anything already cached and scanning
    /// only the rest off the UI thread. DetectCapabilities walks the whole game folder recursively,
    /// so without this the Frame Generation dialog re-scanned every installable game on every open.
    /// </summary>
    private async Task<List<FrameGenerationCapabilities>> GetCapabilitiesAsync(List<Game> games, GpuInfo? gpu)
    {
        var missing = games.Where(game => !_fgCapabilitiesCache.ContainsKey(game.InstallPath)).ToList();
        if (missing.Count > 0)
        {
            var detected = await Task.Run(() =>
            {
                var service = _viewServices.FrameGeneration;
                return missing.Select(game => (game.InstallPath, Caps: service.DetectCapabilities(game, gpu))).ToList();
            });
            foreach (var (path, caps) in detected)
                _fgCapabilitiesCache[path] = caps;
        }

        return games.Select(game => _fgCapabilitiesCache[game.InstallPath]).ToList();
    }

    private static FrameGenerationCapabilities BuildSharedFrameGenerationCapabilities(
        IReadOnlyList<FrameGenerationCapabilities> capabilities)
    {
        var first = capabilities[0];
        var routes = first.AvailableRoutes.AsEnumerable();
        var outputs = first.AvailableOutputs.AsEnumerable();
        var mfgModes = first.AvailableMfgModes.AsEnumerable();

        foreach (var current in capabilities.Skip(1))
        {
            routes = routes.Intersect(current.AvailableRoutes);
            outputs = outputs.Intersect(current.AvailableOutputs);
            mfgModes = mfgModes.Intersect(current.AvailableMfgModes);
        }

        return new FrameGenerationCapabilities
        {
            IsDirectX12 = capabilities.All(item => item.IsDirectX12),
            IsVulkan = capabilities.All(item => item.IsVulkan),
            HasNativeDlssG = capabilities.All(item => item.HasNativeDlssG),
            HasNativeFsr3 = capabilities.All(item => item.HasNativeFsr3),
            HasStreamline = capabilities.All(item => item.HasStreamline),
            HasXeFgDependencies = capabilities.All(item => item.HasXeFgDependencies),
            HasFsrFgDependencies = capabilities.All(item => item.HasFsrFgDependencies),
            HasNukem = capabilities.All(item => item.HasNukem),
            IsIntelArc = capabilities.All(item => item.IsIntelArc),
            SupportsDynamicMfg = capabilities.All(item => item.SupportsDynamicMfg),
            IsAntiCheatDetected = capabilities.Any(item => item.IsAntiCheatDetected),
            AvailableRoutes = routes.ToList(),
            AvailableOutputs = outputs.ToList(),
            AvailableMfgModes = mfgModes.ToList(),
            Warnings = capabilities.SelectMany(item => item.Warnings).Distinct().ToList()
        };
    }

    private void UpdateFrameGenerationSummary()
    {
        var button = this.FindControl<Button>("BtnFrameGeneration");
        var selection = this.FindControl<TextBlock>("TxtFrameGenerationSelection");
        if (button == null || selection == null) return;

        var route = _frameGenerationSettings.Route == FrameGenerationRoute.Auto
            ? Resource("TxtFgRouteAuto", "Auto")
            : GetFrameGenerationRouteSummary(_frameGenerationSettings.Route);
        var output = GetFrameGenerationOutputSummary(_frameGenerationSettings.Output);
        var multiplier = _frameGenerationSettings.MultiFrameMode == MultiFrameGenerationMode.Auto
            ? Resource("TxtOptionAuto", "Auto")
            : _frameGenerationSettings.MultiFrameMode.ToString().Replace("X", "x");

        selection.Text = _frameGenerationSettings.Route == FrameGenerationRoute.Disabled ? route : $"{output} {multiplier}";
        ToolTip.SetTip(button, _frameGenerationSettings.Route == FrameGenerationRoute.Disabled
            ? route
            : $"{route} → {output} · {multiplier}");
    }

    private static string GetFrameGenerationRouteSummary(FrameGenerationRoute route) => route switch
    {
        FrameGenerationRoute.Disabled => Resource("TxtFgRouteDisabled", "Disabled"),
        FrameGenerationRoute.DlssGStreamline => Resource("TxtFgRouteDlssStreamline", "DLSS-G via Streamline"),
        FrameGenerationRoute.Nukem => Resource("TxtFgRouteNukem", "Nukem DLSS-G → FSR3"),
        FrameGenerationRoute.Fsr31Native => Resource("TxtFgRouteFsr31", "Native FSR 3.1 FG"),
        FrameGenerationRoute.Fsr30Native => Resource("TxtFgRouteFsr30", "Native FSR 3.0 FG"),
        FrameGenerationRoute.OptiFg => Resource("TxtFgRouteOptiFg", "OptiFG (experimental)"),
        _ => route.ToString()
    };

    private static string GetFrameGenerationOutputSummary(FrameGenerationOutput output) => output switch
    {
        FrameGenerationOutput.Auto => Resource("TxtOptionAuto", "Auto"),
        FrameGenerationOutput.FsrFg => Resource("TxtFgOutputFsrFg", "FSR FG"),
        FrameGenerationOutput.XeFg => Resource("TxtFgOutputXeFg", "Intel XeFG"),
        FrameGenerationOutput.Nukem => Resource("TxtFgOutputNukem", "Nukem FSR3 FG"),
        FrameGenerationOutput.DlssG => Resource("TxtFgOutputDlssG", "DLSS-G"),
        FrameGenerationOutput.DlssGWithNvngx => Resource("TxtFgOutputDlssGWithNvngx", "DLSS-G + NvNGX"),
        _ => output.ToString()
    };

    private static string Resource(string key, string fallback)
        => Application.Current?.TryFindResource(key, out var value) == true && value is string text
            ? text
            : fallback;

    private static GameFrameGenerationSettings CloneFrameGenerationSettings(GameFrameGenerationSettings source) => new()
    {
        Route = source.Route,
        Output = source.Output,
        MultiFrameMode = source.MultiFrameMode,
        AdvancedMode = source.AdvancedMode,
        DynamicTargetFps = source.DynamicTargetFps,
        NvngxReplacement = source.NvngxReplacement,
        DlssEnablerVersion = source.DlssEnablerVersion
    };

    /// <summary>
    /// Populates CmbExtrasVersion with available Extras versions + a "None" option.
    /// Selects the default based on GPU generation: RDNA 4 → None, others → global default or latest.
    /// </summary>
    private void PopulateExtrasComboBox()
    {
        var cmb = this.FindControl<ComboBox>("CmbExtrasVersion");
        if (cmb == null) return;

        if (!_extrasTabInitialized)
        {
            var defaultVersion = _componentService.Config.DefaultExtrasVersion;
            if (!string.IsNullOrWhiteSpace(defaultVersion) &&
                !defaultVersion.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                _extrasVariant = _componentService.GetDefaultExtrasVariant(defaultVersion);
            }
            _extrasTabInitialized = true;
        }

        UpdateExtrasVariantButtons();
        cmb.SelectionChanged -= CmbExtrasVersion_SelectionChanged;
        cmb.Items.Clear();

        // Add "None" option
        var noneStack = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6 };
        noneStack.Children.Add(new TextBlock { Text = Resource("TxtOptionNone", "None"), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
        cmb.Items.Add(new ComboBoxItem { Content = noneStack, Tag = "none" });

        // Add available versions
        var versions = _componentService.ExtrasAvailableVersions
            .Where(version => _componentService.GetExtrasDllVariant(version) == _extrasVariant)
            .ToList();
        var latestInVariant = versions.FirstOrDefault();
        var customExtrasVersions = _componentService.CustomExtrasVersions;
        foreach (var ver in versions)
        {
            var isLatest = string.Equals(ver, latestInVariant, StringComparison.OrdinalIgnoreCase);
            var stack = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6 };
            stack.Children.Add(new TextBlock { Text = _componentService.GetExtrasDllDisplayName(ver), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
            if (isLatest)
            {
                var badge = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#7C3AED")),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(5, 1),
                    Margin = new Thickness(0, 0, 4, 0),
                    Child = new TextBlock { Text = Resource("TxtLatestBadge", "LATEST"), FontSize = 10, Foreground = Brushes.White, FontWeight = FontWeight.Bold, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }
                };
                stack.Children.Add(badge);
            }
            if (customExtrasVersions.Contains(ver))
            {
                var badge = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#6B7280")),
                    CornerRadius = new CornerRadius(4),
                    Padding = new Thickness(5, 1),
                    Margin = new Thickness(0, 0, 4, 0),
                    Child = new TextBlock { Text = Resource("TxtCustomBadge", "CUSTOM"), FontSize = 10, Foreground = Brushes.White, FontWeight = FontWeight.Bold, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }
                };
                stack.Children.Add(badge);
            }
            cmb.Items.Add(new ComboBoxItem { Content = stack, Tag = ver });
        }

        // Determine default selection
        bool isRdna4OrRdna3 = false;
        bool isRdna2 = false;
        GpuInfo? gpu = null;
        if (_gpuService != null)
        {
            try
            {
                gpu = GpuSelectionHelper.GetPreferredGpu(_gpuService, _componentService.Config.DefaultGpuId);
                isRdna4OrRdna3 = GpuSelectionHelper.IsRdna4(gpu) || GpuSelectionHelper.IsRdna3(gpu);
                isRdna2 = GpuSelectionHelper.IsRdna2(gpu);
            }
            catch (Exception ex) { DebugWindow.Log($"[BulkInstall] GPU detection failed: {ex.Message}"); }
        }

        // Determine target index
        int targetIndex = 0; // Default to None (index 0)
        var globalDefault = _componentService.Config.DefaultExtrasVersion;

        if (!string.IsNullOrEmpty(globalDefault))
        {
            if (globalDefault.Equals("none", StringComparison.OrdinalIgnoreCase))
            {
                targetIndex = 0;
            }
            else
            {
                // Global preference exists (e.g. "v1.0.0"), find it in items
                for (int i = 1; i < cmb.Items.Count; i++)
                {
                    var itemVer = (cmb.Items[i] as ComboBoxItem)?.Tag?.ToString();
                    if (itemVer == globalDefault)
                    {
                        targetIndex = i;
                        break;
                    }
                }

                // If not found (e.g. it was an old version), fallback logic:
                if (targetIndex == 0)
                {
                    // Applying same "intelligent" logic if user's favorite version is gone
                    if (!isRdna4OrRdna3 && versions.Count > 0)
                    {
                        var automaticVersion = _componentService.GetAutomaticExtrasVersion(versions, gpu, isRdna2);
                        targetIndex = automaticVersion == null ? 0 : versions.IndexOf(automaticVersion) + 1;
                    }
                }
            }
        }
        else
        {
            // No global default preference set (DefaultExtrasVersion is null/empty)
            // → Use "intelligent" logic
            if (!isRdna4OrRdna3 && versions.Count > 0)
            {
                var automaticVersion = _componentService.GetAutomaticExtrasVersion(versions, gpu, isRdna2);
                targetIndex = automaticVersion == null ? 0 : versions.IndexOf(automaticVersion) + 1;
            }
            else
            {
                targetIndex = 0; // None
            }
        }

        cmb.SelectedIndex = targetIndex;
        cmb.SelectionChanged += CmbExtrasVersion_SelectionChanged;
        UpdateSelectionCount();
    }

    private void UpdateExtrasVariantButtons()
    {
        var int8 = this.FindControl<Button>("BtnExtrasInt8");
        var fp8 = this.FindControl<Button>("BtnExtrasFp8");
        if (int8 == null || fp8 == null) return;

        void SetActive(Button button)
        {
            button.Classes.Remove("BtnSecondary");
            button.Classes.Add("BtnPrimary");
        }

        void SetInactive(Button button)
        {
            button.Classes.Remove("BtnPrimary");
            button.Classes.Add("BtnSecondary");
        }

        if (_extrasVariant == Fsr4DllVariant.Int8)
        {
            SetActive(int8);
            SetInactive(fp8);
        }
        else
        {
            SetInactive(int8);
            SetActive(fp8);
        }
    }

    private void BtnExtrasInt8_Click(object? sender, RoutedEventArgs e)
    {
        if (_extrasVariant == Fsr4DllVariant.Int8) return;
        _extrasVariant = Fsr4DllVariant.Int8;
        PopulateExtrasComboBox();
    }

    private void BtnExtrasFp8_Click(object? sender, RoutedEventArgs e)
    {
        if (_extrasVariant == Fsr4DllVariant.Fp8) return;
        _extrasVariant = Fsr4DllVariant.Fp8;
        PopulateExtrasComboBox();
    }

    private void CmbExtrasVersion_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        UpdateSelectionCount();
    }

    private static Border CreateFsr4VariantBadge(Fsr4DllVariant variant) => new()
    {
        CornerRadius = new CornerRadius(4),
        Background = new SolidColorBrush(Color.Parse(variant == Fsr4DllVariant.Fp8 ? "#2563EB" : "#16A34A")),
        Padding = new Thickness(5, 1),
        Child = new TextBlock { Text = variant == Fsr4DllVariant.Fp8 ? "FP8" : "INT8", FontSize = 10, Foreground = Brushes.White, FontWeight = FontWeight.Bold }
    };

    private void PopulateOptiPatcherComboBox()
    {
        var cmb = this.FindControl<ComboBox>("CmbOptiPatcherVersion");
        if (cmb == null) return;

        cmb.Items.Clear();
        cmb.Items.Add(new ComboBoxItem { Content = Resource("TxtOptionNone", "None"), Tag = "none", Classes = { "SentinelOption" } });

        var versions = _componentService.OptiPatcherAvailableVersions;
        foreach (var ver in versions)
        {
            bool isLatest = ver == _componentService.LatestOptiPatcherVersion;
            cmb.Items.Add(BuildVersionItem(ver, isBeta: false, isLatest: isLatest));
        }

        // Respect configured default
        int targetIndex = 0;
        var savedDefault = _componentService.Config.DefaultOptiPatcherVersion;
        if (!string.IsNullOrEmpty(savedDefault) && !savedDefault.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            for (int i = 1; i < cmb.Items.Count; i++)
            {
                if (cmb.Items[i] is ComboBoxItem ci &&
                    string.Equals(ci.Tag?.ToString(), savedDefault, StringComparison.OrdinalIgnoreCase))
                {
                    targetIndex = i;
                    break;
                }
            }
        }

        cmb.SelectedIndex = targetIndex;
    }

    private void PopulateFakenvapiComboBox()
    {
        var cmb = this.FindControl<ComboBox>("CmbFakenvapiVersion");
        if (cmb == null) return;

        cmb.Items.Clear();
        cmb.Items.Add(new ComboBoxItem { Content = Resource("TxtOptionNone", "None"), Tag = "none", Classes = { "SentinelOption" } });

        var versions = _componentService.FakenvapiAvailableVersions;
        foreach (var ver in versions)
        {
            var isLatest = ver == _componentService.LatestFakenvapiVersion;
            cmb.Items.Add(BuildVersionItem(ver, isBeta: false, isLatest: isLatest));
        }

        cmb.Items.Add(ComboActionItemHelper.Build(this, GetResourceString("TxtManageVersionsEllipsis", "Manage versions\u2026"), "__manage__"));

        // Pre-select configured default
        var savedFakenvapi = _componentService.Config.DefaultFakenvapiVersion;
        cmb.SelectedIndex = 0;
        if (!string.IsNullOrEmpty(savedFakenvapi) && !savedFakenvapi.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            for (int i = 1; i < cmb.Items.Count; i++)
            {
                if ((cmb.Items[i] as ComboBoxItem)?.Tag?.ToString() == savedFakenvapi)
                {
                    cmb.SelectedIndex = i;
                    break;
                }
            }
        }

        cmb.SelectionChanged += (s, e) =>
        {
            if (cmb.SelectedItem is ComboBoxItem item && item.Tag?.ToString() == "__manage__")
            {
                cmb.SelectedIndex = 0;
                var cacheWindow = new CacheManagementWindow("fakenvapi");
                cacheWindow.ShowDialog(this);
            }
        };
    }

    private void PopulateNukemFGComboBox()
    {
        var cmb = this.FindControl<ComboBox>("CmbNukemFGVersion");
        if (cmb == null) return;

        cmb.Items.Clear();
        cmb.Items.Add(new ComboBoxItem { Content = Resource("TxtOptionNone", "None"), Tag = "none", Classes = { "SentinelOption" } });

        var versions = _componentService.GetDownloadedNukemFGVersions();
        foreach (var ver in versions)
        {
            cmb.Items.Add(new ComboBoxItem { Content = ver, Tag = ver });
        }

        cmb.Items.Add(ComboActionItemHelper.Build(this, GetResourceString("TxtManageVersionsEllipsis", "Manage versions\u2026"), "__manage__"));

        // Pre-select configured default
        var savedNukemFG = _componentService.Config.DefaultNukemFGVersion;
        cmb.SelectedIndex = 0;
        if (!string.IsNullOrEmpty(savedNukemFG) && !savedNukemFG.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            for (int i = 1; i < cmb.Items.Count; i++)
            {
                if ((cmb.Items[i] as ComboBoxItem)?.Tag?.ToString() == savedNukemFG)
                {
                    cmb.SelectedIndex = i;
                    break;
                }
            }
        }

        cmb.SelectionChanged += (s, e) =>
        {
            if (cmb.SelectedItem is ComboBoxItem item && item.Tag?.ToString() == "__manage__")
            {
                cmb.SelectedIndex = 0;
                var cacheWindow = new CacheManagementWindow("nukemfg");
                cacheWindow.ShowDialog(this);
            }
        };
    }
}
