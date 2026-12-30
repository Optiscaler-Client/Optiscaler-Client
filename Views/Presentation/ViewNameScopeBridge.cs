using Avalonia.Controls;
using Avalonia.LogicalTree;

namespace OptiscalerClient.Views.Presentation;

/// <summary>
/// Rebuilds the MainWindow name scope after the five views moved into UserControls.
///
/// Avalonia registers a name in the closest name scope, and a UserControl owns its own scope.
/// Gamepad navigation and the shell look controls up through the MainWindow scope by string name,
/// so without this bridge the extracted views would be invisible to them. After XAML loading the
/// logical tree is complete; re-registering every named control in one window-level scope keeps
/// all previously used names (and their focus order) working unchanged.
/// </summary>
public static class ViewNameScopeBridge
{
    public static void Install(Window window)
    {
        var scope = new NameScope();
        foreach (var control in window.GetLogicalDescendants().OfType<Control>().SelectMany(WithFlyoutContent))
        {
            if (string.IsNullOrEmpty(control.Name)) continue;
            if (scope.Find(control.Name) != null) continue; // Names were unique in the old shell too.
            scope.Register(control.Name, control);
        }
        scope.Complete();
        NameScope.SetNameScope(window, scope);
    }

    /// <summary>
    /// A flyout's content only joins the logical tree while it is open, so walk it explicitly.
    /// Without this the game filter checkboxes were never found and the filters did nothing.
    /// </summary>
    private static IEnumerable<Control> WithFlyoutContent(Control control) =>
        control is Button { Flyout: Flyout { Content: Control content } }
            ? content.GetSelfAndLogicalDescendants().OfType<Control>().Prepend(control)
            : [control];
}
