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
    /// <summary>
    /// Populates the OptiScaler channel tabs/combo and the Extras/OptiPatcher/Fakenvapi/NukemFG
    /// selectors from whatever ComponentManagementService already has cached (the on-disk cache
    /// loaded once, statically, when that service was constructed — see
    /// ComponentManagementService.LoadReleasesCache/RebuildInMemoryCacheFromReleases). Mirrors
    /// ManageGameWindow.PopulateVersionSelectors, which is deliberately called twice: once
    /// immediately (this), then again after CheckForUpdatesAsync resolves. Safe to call multiple
    /// times — every Populate* method here detaches/reattaches its own handlers.
    /// </summary>
    private void PopulateAllVersionSelectors()
    {
        var customVersions = _componentService.CustomVersions;

        // Show/hide Custom tab
        var btnCustom = this.FindControl<Button>("BtnOptiCustom");
        var gridTabs = this.FindControl<Grid>("GridOptiTabs");
        bool hasCustom = customVersions.Count > 0;
        if (btnCustom != null) btnCustom.IsVisible = hasCustom;
        if (gridTabs != null)
            gridTabs.ColumnDefinitions = hasCustom
                ? new ColumnDefinitions("*,*,*,*")
                : new ColumnDefinitions("*,*,*");

        // Determine initial tab on first load
        if (!_optiTabInitialized)
        {
            var configDefault = _componentService.EffectiveDefaultOptiScalerVersion;
            _optiShowingBeta = !string.IsNullOrEmpty(configDefault) &&
                               _componentService.BetaVersions.Contains(configDefault);
            _optiShowingNightly = !string.IsNullOrEmpty(configDefault) &&
                                  _componentService.NightlyVersions.Contains(configDefault);
            _optiShowingCustom = !string.IsNullOrEmpty(configDefault) &&
                                 customVersions.Contains(configDefault);
            if (_optiShowingCustom || _optiShowingNightly) _optiShowingBeta = false;
            if (_optiShowingCustom) _optiShowingNightly = false;
            _optiTabInitialized = true;
        }

        DebugWindow.Log($"[BulkInstall] PopulateAllVersionSelectors: hasCustom={hasCustom}, " +
            $"nightlyCount={_componentService.NightlyVersions.Count}, showingNightly={_optiShowingNightly}, " +
            $"BtnOptiNightly found={this.FindControl<Button>("BtnOptiNightly") != null}.");

        UpdateOptiChannelButtons();
        PopulateOptiVersionCombo();
        PopulateExtrasComboBox();
        PopulateOptiPatcherComboBox();
        PopulateFakenvapiComboBox();
        PopulateNukemFGComboBox();
    }

    private async Task LoadVersionsAsync()
    {
        // Populate immediately from whatever's already cached — same "no ~1s popup delay" fix
        // ManageGameWindow.LoadDataAsync applies: without this, the window's first frame (and any
        // interaction before CheckForUpdatesAsync below resolves) saw the 3-column tab row/empty
        // combo the network refresh was about to replace, instead of the real cached channels.
        PopulateAllVersionSelectors();
        var defaultSelections = SnapshotVersionSelections();

        // Always ask the service to refresh. It observes the normal cooldown, except when a
        // newly introduced channel (such as Nightly) is missing from an older local cache.
        try { await _componentService.CheckForUpdatesAsync(); }
        catch (GitHubRateLimitException) { /* rate limited — keep what's cached */ }
        catch (Exception) { /* network error — keep what's cached */ }

        // Re-populate with whatever the check refreshed (or the same cached data if the check was
        // skipped/failed) — mirrors ManageGameWindow's own second PopulateVersionSelectors call.
        // Repopulating resets every combo to its default, silently discarding anything the user
        // picked while the check was in flight: put those picks back (untouched combos keep the
        // refreshed default, so a newly fetched latest version still wins there).
        Dispatcher.UIThread.Post(() =>
        {
            var userSelections = SnapshotVersionSelections();
            PopulateAllVersionSelectors();
            foreach (var (comboName, tag) in userSelections)
            {
                if (tag == null || tag == defaultSelections.GetValueOrDefault(comboName)) continue;
                var cmb = this.FindControl<ComboBox>(comboName);
                var item = cmb?.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag?.ToString() == tag);
                if (item != null) cmb!.SelectedItem = item;
            }
        });
    }

    private static readonly string[] VersionComboNames =
        { "CmbOptiVersion", "CmbExtrasVersion", "CmbOptiPatcherVersion", "CmbFakenvapiVersion", "CmbNukemFGVersion" };

    private Dictionary<string, string?> SnapshotVersionSelections() =>
        VersionComboNames.ToDictionary(
            name => name,
            name => (this.FindControl<ComboBox>(name)?.SelectedItem as ComboBoxItem)?.Tag?.ToString());

    private void PopulateOptiVersionCombo()
    {
        var allVersions = _componentService.OptiScalerAvailableVersions;
        var betaVersions = _componentService.BetaVersions;
        var nightlyVersions = _componentService.NightlyVersions;
        var customVersions = _componentService.CustomVersions;
        var latestStable = _componentService.LatestStableVersion;
        var latestBeta = _componentService.LatestBetaVersion;
        var latestNightly = _componentService.LatestNightlyVersion;
        string? latestInChannel = _optiShowingCustom ? null : _optiShowingNightly ? latestNightly : (_optiShowingBeta ? latestBeta : latestStable);
        string latestBadgeColor = _optiShowingNightly ? "#0EA5E9" : _optiShowingBeta ? "#D4A017" : "#7C3AED";

        var cmb = this.FindControl<ComboBox>("CmbOptiVersion");
        if (cmb == null) return;

        cmb.SelectionChanged -= CmbOptiVersion_SelectionChanged;
        cmb.Items.Clear();

        // "None" always comes first — lets the user do a batch DLL-only swap (see
        // RunBulkDllSwapAsync) without installing OptiScaler at all. Never auto-selected by the
        // logic below; only reached if the user picks it manually.
        cmb.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtOptionNone", "None"), Tag = "none", Classes = { "SentinelOption" } });

        if (allVersions.Count == 0 && !_optiShowingCustom)
        {
            cmb.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtNoVersionsAvailable", "No versions available"), IsEnabled = false });
            cmb.SelectedIndex = 0;
            cmb.IsEnabled = true;
            cmb.SelectionChanged += CmbOptiVersion_SelectionChanged;
            UpdateSelectionCount();
            return;
        }

        System.Collections.Generic.List<string> versionsToShow;
        if (_optiShowingCustom)
            versionsToShow = allVersions.Where(v => customVersions.Contains(v)).ToList();
        else
            versionsToShow = allVersions.Where(v => !customVersions.Contains(v) &&
                nightlyVersions.Contains(v) == _optiShowingNightly &&
                betaVersions.Contains(v) == _optiShowingBeta).ToList();

        if (versionsToShow.Count == 0)
        {
            cmb.Items.Add(new ComboBoxItem { Content = GetResourceString("TxtNoVersionsAvailable", "No versions available"), IsEnabled = false });
            cmb.SelectedIndex = 0;
            cmb.IsEnabled = true;
            cmb.SelectionChanged += CmbOptiVersion_SelectionChanged;
            UpdateSelectionCount();
            return;
        }

        cmb.IsEnabled = true;

        foreach (var ver in versionsToShow)
        {
            bool isLatest = string.Equals(ver, latestInChannel, StringComparison.OrdinalIgnoreCase);
            ComboBoxItem cbi;
            if (isLatest)
            {
                var stack = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6 };
                stack.Children.Add(new TextBlock { Text = ver, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
                stack.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(Color.Parse(latestBadgeColor)),
                    Padding = new Thickness(5, 1),
                    Child = new TextBlock { Text = Resource("TxtLatestBadge", "LATEST"), FontSize = 10, Foreground = Brushes.White, FontWeight = FontWeight.Bold }
                });
                cbi = new ComboBoxItem { Content = stack, Tag = ver };
            }
            else
            {
                cbi = new ComboBoxItem { Content = ver, Tag = ver };
            }
            cmb.Items.Add(cbi);
        }

        // Index 0 is always "None" and is never picked here — it only gets selected by explicit
        // user action, per the DLL-swap feature's requirement that it never becomes a silent default.
        int selectedIndex = 1;
        var configDefault = _componentService.EffectiveDefaultOptiScalerVersion;
        bool defaultInChannel = !string.IsNullOrEmpty(configDefault) &&
            (_optiShowingCustom
                ? customVersions.Contains(configDefault)
                : !customVersions.Contains(configDefault) &&
                  nightlyVersions.Contains(configDefault) == _optiShowingNightly &&
                  betaVersions.Contains(configDefault) == _optiShowingBeta);
        if (defaultInChannel)
        {
            for (int i = 1; i < cmb.Items.Count; i++)
            {
                if (cmb.Items[i] is ComboBoxItem ci &&
                    string.Equals(ci.Tag?.ToString(), configDefault, StringComparison.OrdinalIgnoreCase))
                {
                    selectedIndex = i;
                    break;
                }
            }
        }

        cmb.SelectedIndex = selectedIndex;
        cmb.SelectionChanged += CmbOptiVersion_SelectionChanged;
        // Rebuilding detaches the event handler, so keep the button-state in sync with
        // the newly selected first version when switching Stable/Beta/Nightly.
        UpdateSelectionCount();
    }

    private void UpdateOptiChannelButtons()
    {
        var btnStable = this.FindControl<Button>("BtnOptiStable");
        var btnBeta = this.FindControl<Button>("BtnOptiBeta");
        var btnNightly = this.FindControl<Button>("BtnOptiNightly");
        var btnCustom = this.FindControl<Button>("BtnOptiCustom");
        if (btnStable == null || btnBeta == null || btnNightly == null) return;

        void SetActive(Button b) { b.Classes.Remove("BtnSecondary"); b.Classes.Add("BtnPrimary"); }
        void SetInactive(Button b) { b.Classes.Remove("BtnPrimary"); b.Classes.Add("BtnSecondary"); }

        if (_optiShowingCustom)
        {
            SetInactive(btnStable);
            SetInactive(btnBeta);
            SetInactive(btnNightly);
            if (btnCustom != null) SetActive(btnCustom);
        }
        else if (_optiShowingNightly)
        {
            SetInactive(btnStable);
            SetInactive(btnBeta);
            SetActive(btnNightly);
            if (btnCustom != null) SetInactive(btnCustom);
        }
        else if (_optiShowingBeta)
        {
            SetInactive(btnStable);
            SetActive(btnBeta);
            SetInactive(btnNightly);
            if (btnCustom != null) SetInactive(btnCustom);
        }
        else
        {
            SetActive(btnStable);
            SetInactive(btnBeta);
            SetInactive(btnNightly);
            if (btnCustom != null) SetInactive(btnCustom);
        }
    }

    private void BtnOptiStable_Click(object? sender, RoutedEventArgs e)
    {
        if (!_optiShowingBeta && !_optiShowingNightly && !_optiShowingCustom) return;
        _optiShowingBeta = false;
        _optiShowingNightly = false;
        _optiShowingCustom = false;
        UpdateOptiChannelButtons();
        PopulateOptiVersionCombo();
    }

    private void BtnOptiBeta_Click(object? sender, RoutedEventArgs e)
    {
        if (_optiShowingBeta) return;
        _optiShowingBeta = true;
        _optiShowingNightly = false;
        _optiShowingCustom = false;
        UpdateOptiChannelButtons();
        PopulateOptiVersionCombo();
    }

    private void BtnOptiCustom_Click(object? sender, RoutedEventArgs e)
    {
        if (_optiShowingCustom) return;
        _optiShowingCustom = true;
        _optiShowingBeta = false;
        _optiShowingNightly = false;
        UpdateOptiChannelButtons();
        PopulateOptiVersionCombo();
    }

    private void BtnOptiNightly_Click(object? sender, RoutedEventArgs e)
    {
        if (_optiShowingNightly) return;
        _optiShowingNightly = true;
        _optiShowingBeta = false;
        _optiShowingCustom = false;
        UpdateOptiChannelButtons();
        PopulateOptiVersionCombo();
    }

    private static ComboBoxItem BuildVersionItem(string ver, bool isBeta, bool isLatest)
    {
        var stack = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 6 };
        stack.Children.Add(new TextBlock { Text = ver, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });

        if (isBeta)
        {
            var badge = new Border
            {
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Color.Parse("#D4A017")),
                Padding = new Thickness(5, 1),
                Child = new TextBlock { Text = Resource("TxtBadgeBeta", "BETA"), FontSize = 10, Foreground = Brushes.White, FontWeight = FontWeight.Bold }
            };
            stack.Children.Add(badge);
        }

        if (isLatest)
        {
            var badge = new Border
            {
                CornerRadius = new CornerRadius(4),
                Background = new SolidColorBrush(Color.Parse("#7C3AED")),
                Padding = new Thickness(5, 1),
                Child = new TextBlock { Text = Resource("TxtLatestBadge", "LATEST"), FontSize = 10, Foreground = Brushes.White, FontWeight = FontWeight.Bold }
            };
            stack.Children.Add(badge);
        }

        return new ComboBoxItem { Content = stack, Tag = ver };
    }
}
