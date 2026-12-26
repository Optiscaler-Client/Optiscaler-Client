using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Views;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Shared behavior for the version/channel selectors reused across ManageGameWindow,
/// BulkInstallWindow and ManageDefaultVersionsWindow.
/// </summary>
public static class VersionComboHelper
{
    private static readonly ConditionalWeakTable<ComboBox, EventHandler<SelectionChangedEventArgs>> ManageHandlers = new();

    public static void UpdateChannelButtons(
        Button? stable,
        Button? beta,
        Button? nightly,
        Button? custom,
        bool showingCustom,
        bool showingNightly,
        bool showingBeta)
    {
        if (stable == null || beta == null || nightly == null) return;

        void SetActive(Button b) { b.Classes.Remove("BtnSecondary"); b.Classes.Add("BtnPrimary"); }
        void SetInactive(Button b) { b.Classes.Remove("BtnPrimary"); b.Classes.Add("BtnSecondary"); }

        if (showingCustom)
        {
            SetInactive(stable);
            SetInactive(beta);
            SetInactive(nightly);
            if (custom != null) SetActive(custom);
        }
        else if (showingNightly)
        {
            SetInactive(stable);
            SetInactive(beta);
            SetActive(nightly);
            if (custom != null) SetInactive(custom);
        }
        else if (showingBeta)
        {
            SetInactive(stable);
            SetActive(beta);
            SetInactive(nightly);
            if (custom != null) SetInactive(custom);
        }
        else
        {
            SetActive(stable);
            SetInactive(beta);
            SetInactive(nightly);
            if (custom != null) SetInactive(custom);
        }
    }

    public static void UpdateExtrasVariantButtons(Button? int8, Button? fp8, Fsr4DllVariant variant)
    {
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

        if (variant == Fsr4DllVariant.Int8)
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

    public static Border CreateFsr4VariantBadge(Fsr4DllVariant variant, bool centerVertically)
    {
        var text = new TextBlock
        {
            Text = variant == Fsr4DllVariant.Fp8 ? "FP8" : "INT8",
            FontSize = 10,
            Foreground = Brushes.White,
            FontWeight = FontWeight.Bold
        };
        if (centerVertically)
            text.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        return new Border
        {
            CornerRadius = new CornerRadius(4),
            Background = new SolidColorBrush(Color.Parse(variant == Fsr4DllVariant.Fp8 ? "#2563EB" : "#16A34A")),
            Padding = new Thickness(5, 1),
            Child = text
        };
    }

    public static int FindItemIndexByTag(
        ComboBox cmb,
        string? tag,
        int startIndex = 0,
        StringComparison comparison = StringComparison.Ordinal)
    {
        if (startIndex < 0) startIndex = 0;
        for (int i = startIndex; i < cmb.Items.Count; i++)
        {
            if (string.Equals((cmb.Items[i] as ComboBoxItem)?.Tag?.ToString(), tag, comparison))
                return i;
        }
        return -1;
    }

    public static bool SelectItemByTag(
        ComboBox cmb,
        string? tag,
        int startIndex = 0,
        StringComparison comparison = StringComparison.Ordinal)
    {
        int index = FindItemIndexByTag(cmb, tag, startIndex, comparison);
        if (index < 0) return false;
        cmb.SelectedIndex = index;
        return true;
    }

    public static void PopulateOptiPatcherCombo(
        ComboBox cmb,
        IReadOnlyList<string> versions,
        string noneText,
        Func<string, ComboBoxItem> buildVersionItem,
        bool includeAutoSentinel,
        string? targetVersion,
        int fallbackIndex = 0,
        int searchStartIndex = 1,
        StringComparison comparison = StringComparison.OrdinalIgnoreCase)
    {
        cmb.Items.Clear();

        if (includeAutoSentinel)
            cmb.Items.Add(new ComboBoxItem { Content = "Auto", Tag = "auto", Classes = { "SentinelOption" } });

        cmb.Items.Add(new ComboBoxItem { Content = noneText, Tag = "none", Classes = { "SentinelOption" } });

        if (versions.Count == 0)
        {
            cmb.SelectedIndex = 0;
            return;
        }

        foreach (var ver in versions)
            cmb.Items.Add(buildVersionItem(ver));

        int targetIndex = fallbackIndex;
        if (!string.IsNullOrEmpty(targetVersion) && !targetVersion.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            int found = FindItemIndexByTag(cmb, targetVersion, searchStartIndex, comparison);
            if (found >= 0) targetIndex = found;
        }

        cmb.SelectedIndex = targetIndex;
    }

    public static void PopulateNoneVersionsManageCombo(
        Window owner,
        ComboBox cmb,
        IReadOnlyList<string> versions,
        string noneText,
        string? savedVersion,
        Func<string, ComboBoxItem>? buildVersionItem = null,
        bool includeLatestSentinel = false,
        string latestSentinelText = "Latest version available",
        string? manageText = null,
        string? manageSection = null)
    {
        cmb.Items.Clear();

        cmb.Items.Add(new ComboBoxItem { Content = noneText, Tag = "none", Classes = { "SentinelOption" } });

        if (includeLatestSentinel)
        {
            cmb.Items.Add(new ComboBoxItem
            {
                Content = latestSentinelText,
                Tag = ComponentManagementService.LatestAvailableTag,
                Classes = { "SentinelOption" }
            });
        }

        foreach (var ver in versions)
            cmb.Items.Add(buildVersionItem != null ? buildVersionItem(ver) : new ComboBoxItem { Content = ver, Tag = ver });

        if (manageText != null)
            cmb.Items.Add(ComboActionItemHelper.Build(owner, manageText, "__manage__"));

        cmb.SelectedIndex = 0;
        if (!string.IsNullOrEmpty(savedVersion) && !savedVersion.Equals("none", StringComparison.OrdinalIgnoreCase))
            SelectItemByTag(cmb, savedVersion, startIndex: 1);

        if (manageText != null && manageSection != null)
        {
            string section = manageSection;
            EventHandler<SelectionChangedEventArgs> handler = (s, e) =>
            {
                if (cmb.SelectedItem is ComboBoxItem item && item.Tag?.ToString() == "__manage__")
                {
                    cmb.SelectedIndex = 0;
                    var cacheWindow = new CacheManagementWindow(section);
                    SafeFireAndForget.Run(() => cacheWindow.ShowDialog(owner), context: nameof(PopulateNoneVersionsManageCombo));
                }
            };
            if (ManageHandlers.TryGetValue(cmb, out var previous))
                cmb.SelectionChanged -= previous;
            cmb.SelectionChanged += handler;
            ManageHandlers.AddOrUpdate(cmb, handler);
        }
    }
}
