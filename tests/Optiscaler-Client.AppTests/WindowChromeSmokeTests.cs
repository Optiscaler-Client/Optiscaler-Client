using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Avalonia.Controls;
using OptiscalerClient.Views;
using Xunit;

namespace OptiscalerClient.AppTests;

/// <summary>
/// Smoke coverage for the phase-2 window chrome / dialog base migration. The AppTests project
/// intentionally has no Avalonia.Headless dependency (it is not available in this solution and
/// the csproj is outside this change), so these tests verify the compiled types and the XAML /
/// code-behind contracts without opening a window: control names, focus-order markup, localized
/// resources and the removal of the old per-window drag/dim/suspend wiring.
/// </summary>
public class WindowChromeSmokeTests
{
    private static readonly string[] MigratedWindows =
    [
        "ConfirmDialog.axaml",
        "ManageScanSourcesWindow.axaml",
        "ManageDefaultVersionsWindow.axaml",
    ];

    private static string SourceRoot
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "OptiscalerClient.csproj")))
                    return directory.FullName;
                directory = directory.Parent;
            }
            throw new InvalidOperationException("Could not locate OptiscalerClient.csproj above the test assembly.");
        }
    }

    private static string View(string file) => File.ReadAllText(Path.Combine(SourceRoot, "Views", file));

    [Fact]
    public void SharedChromeAndDialogBaseTypesAreCompiled()
    {
        var assembly = typeof(ConfirmDialog).Assembly;
        var chrome = assembly.GetType("OptiscalerClient.Views.Controls.WindowChrome");
        var behavior = assembly.GetType("OptiscalerClient.Views.Controls.WindowChromeBehavior");

        Assert.NotNull(chrome);
        Assert.NotNull(behavior);
        Assert.True(typeof(UserControl).IsAssignableFrom(chrome!));
        Assert.True(typeof(Window).IsAssignableFrom(typeof(DialogWindowBase)));
        Assert.True(typeof(DialogWindowBase).IsAssignableFrom(typeof(ConfirmDialog)));
        Assert.True(typeof(DialogWindowBase).IsAssignableFrom(typeof(ManageScanSourcesWindow)));
        Assert.NotNull(chrome!.GetEvent("CloseRequested"));
        Assert.NotNull(chrome.GetMethod("AttachBehavior"));
        Assert.NotNull(chrome.GetProperty("Title"));
        Assert.NotNull(chrome.GetProperty("Subtitle"));
        Assert.NotNull(chrome.GetProperty("IsGamepadModeActive"));
        Assert.NotNull(behavior!.GetMethod("AttachGamepadBack"));
        Assert.NotNull(behavior.GetMethod("HideDimNow"));
        Assert.NotNull(behavior.GetMethod("SetGamepadModeActive"));
    }

    [Fact]
    public void MigratedWindowsUseSharedChromeAndDropInlinedTitleBar()
    {
        foreach (var file in MigratedWindows)
        {
            var xaml = View(file);
            Assert.Contains("xmlns:controls=\"clr-namespace:OptiscalerClient.Views.Controls\"", xaml);
            Assert.Contains("<controls:WindowChrome", xaml);
            Assert.DoesNotContain("Name=\"TitleBar\"", xaml);
        }
    }

    [Fact]
    public void SharedChromeKeepsLegacyControlNames()
    {
        var xaml = View(Path.Combine("Controls", "WindowChrome.axaml"));
        Assert.Contains("x:Class=\"OptiscalerClient.Views.Controls.WindowChrome\"", xaml);
        foreach (var name in new[]
                 {
                     "TitleBar", "TxtIcon", "TxtTitle", "TxtSubtitle", "TitleContentHost",
                     "BtnCloseTop", "TxtCloseIconX", "BadgeCloseGamepadB",
                 })
        {
            Assert.Contains($"Name=\"{name}\"", xaml);
        }
    }

    [Fact]
    public void ConfirmDialogKeepsControlNamesAndUsesLocalizedLabels()
    {
        var xaml = View("ConfirmDialog.axaml");

        // Names consumed by code-behind, gamepad navigation and tests must survive the migration.
        foreach (var name in new[]
                 {
                     "RootPanel", "MainGrid", "Chrome", "TxtMessage", "PnlOptions", "PnlNotice",
                     "BadgeInfo", "TxtLink", "PnlCopyable", "BtnCopy", "BtnCancel", "BtnThird", "BtnConfirm",
                 })
        {
            Assert.Contains($"Name=\"{name}\"", xaml);
        }

        Assert.Contains("Content=\"{DynamicResource TxtCancel}\"", xaml);
        Assert.Contains("Content=\"{DynamicResource TxtBtnConfirm}\"", xaml);
        Assert.DoesNotContain("Content=\"Cancel\"", xaml);
        Assert.DoesNotContain("Content=\"Confirm\"", xaml);
        Assert.DoesNotContain("Content=\"Continue\"", xaml); // caller supplies localized third-button text

        var english = XDocument.Load(Path.Combine(SourceRoot, "Languages", "Strings.en.axaml"));
        var keys = english.Descendants()
            .Select(e => e.Attribute(XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Key")?.Value)
            .Where(key => key is not null)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Contains("TxtCancel", keys);
        Assert.Contains("TxtBtnConfirm", keys);
    }

    [Fact]
    public void MigratedDialogsCentralizeDimDragAndGamepadSuspension()
    {
        foreach (var file in new[] { "ConfirmDialog.axaml.cs", "ManageScanSourcesWindow.axaml.cs" })
        {
            var code = View(file);
            Assert.Contains(": DialogWindowBase", code);
            Assert.Contains("InitializeDialogBehavior", code);
            Assert.DoesNotContain("DialogDimHelper.Register", code);
            Assert.DoesNotContain("BeginMoveDrag", code);
            Assert.DoesNotContain("host.SuspendInput()", code);
            Assert.DoesNotContain("closedHost.ResumeInput()", code);
            Assert.Contains("AttachGamepadBack", code);
        }
    }

    [Fact]
    public void RemainingWindowsStillHaveTheirOwnTitleBarAndAreTrackedForFollowUp()
    {
        var remaining = Directory.GetFiles(Path.Combine(SourceRoot, "Views"), "*.axaml")
            .Select(path => Path.GetFileName(path))
            .Where(file => MigratedWindows.Contains(file) == false)
            .Where(file => View(file).Contains("Name=\"TitleBar\"", StringComparison.Ordinal))
            .OrderBy(file => file, StringComparer.Ordinal)
            .ToArray();

        // 23 windows originally had a TitleBar, three were migrated here,
        // and two legacy profile windows were removed.
        Assert.Equal(18, remaining.Length);
        Assert.Contains("PromptDialog.axaml", remaining);
        Assert.DoesNotContain("ConfirmDialog.axaml", remaining);
    }
}
