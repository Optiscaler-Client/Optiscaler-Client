using System;

namespace OptiscalerClient.Views.Presentation;

/// <summary>The five top-level views toggled by the MainWindow shell.</summary>
public enum AppView
{
    Games,
    Profiles,
    ProfileEditor,
    Settings,
    Help,
}

/// <summary>
/// Navigation contract for the shell. Kept UI-agnostic so it can be replaced and tested without
/// opening a window; MainWindow supplies the view activation and page-selection callbacks.
/// </summary>
public interface INavigationService
{
    AppView CurrentView { get; }
    event EventHandler<AppView>? ViewChanged;
    void Navigate(AppView view);
}

/// <summary>Simple, synchronous navigation implementation used by MainWindow.</summary>
public sealed class NavigationService : INavigationService
{
    private readonly Action<AppView> _activate;

    public NavigationService(Action<AppView> activate)
    {
        _activate = activate ?? throw new ArgumentNullException(nameof(activate));
        CurrentView = AppView.Games;
    }

    public AppView CurrentView { get; private set; }

    public event EventHandler<AppView>? ViewChanged;

    public void Navigate(AppView view)
    {
        // Re-selecting the current tab still refreshes its content (as the old click handlers did).
        CurrentView = view;
        _activate(view);
        ViewChanged?.Invoke(this, view);
    }
}
