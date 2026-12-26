using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia.Controls;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Shared code-behind plumbing for borderless dialogs that still own their inlined title bar:
/// fade-in on open, animated close, and title-bar drag-move.
/// </summary>
public static class DialogChromeHelper
{
    private const int CloseAnimationDelayMs = 220;

    private static readonly ConditionalWeakTable<Window, object> ClosingWindows = new();

    /// <summary>Runs the standard fade-in: shows the window, then fades its RootPanel in.</summary>
    public static void ApplyFadeIn(Window window)
    {
        window.Opacity = 1;
        var rootPanel = window.FindControl<Panel>("RootPanel");
        if (rootPanel != null)
        {
            AnimationHelper.SetupPanelTransition(rootPanel);
            rootPanel.Opacity = 1;
        }
    }

    /// <summary>Wires <see cref="ApplyFadeIn"/> to the window's Opened event.</summary>
    public static void AttachFadeIn(Window window)
    {
        window.Opened += (_, _) => ApplyFadeIn(window);
    }

    /// <summary>Wires the window's TitleBar border to native drag-move.</summary>
    public static void AttachTitleBarDrag(Window window)
    {
        var titleBar = window.FindControl<Border>("TitleBar");
        if (titleBar != null)
            titleBar.PointerPressed += (_, e) => window.BeginMoveDrag(e);
    }

    /// <summary>
    /// Fades out RootPanel, hides the owner dim overlay immediately, and closes after the
    /// standard animation delay. Repeated calls while already closing are ignored.
    /// </summary>
    public static async Task CloseAnimatedAsync(Window window)
    {
        if (!TryBeginClose(window)) return;
        await Task.Delay(CloseAnimationDelayMs);
        window.Close();
    }

    /// <summary>Bool-result overload of <see cref="CloseAnimatedAsync(Window)"/>.</summary>
    public static async Task CloseAnimatedAsync(Window window, bool result)
    {
        if (!TryBeginClose(window)) return;
        await Task.Delay(CloseAnimationDelayMs);
        window.Close(result);
    }

    private static bool TryBeginClose(Window window)
    {
        if (ClosingWindows.TryGetValue(window, out _)) return false;
        ClosingWindows.Add(window, new object());

        DialogDimHelper.HideDimNow(window);
        var rootPanel = window.FindControl<Panel>("RootPanel");
        if (rootPanel != null) rootPanel.Opacity = 0;
        return true;
    }
}
