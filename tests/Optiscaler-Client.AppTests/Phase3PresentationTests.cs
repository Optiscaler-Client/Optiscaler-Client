using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using OptiscalerClient.Views.Presentation;
using Xunit;

namespace OptiscalerClient.AppTests;

/// <summary>
/// Phase 3 smoke coverage. The AppTests project has no Avalonia headless dependency, so these
/// tests verify the compiled seams plus the XAML/name contracts that gamepad navigation relies on.
/// </summary>
public class Phase3PresentationTests
{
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

    private static string View(string relative) => File.ReadAllText(Path.Combine(SourceRoot, "Views", relative));

    public static TheoryData<string, string[]> Views => new()
    {
        { "GamesView", ["LstGames", "LstGamesGrid", "TxtSearch", "BtnScan", "BtnFilters", "BtnBulkInstall", "BtnFastInstall", "BtnManageGame", "BtnManageGameGrid"] },
        { "ProfilesView", ["PnlProfilesView", "BtnNewProfileView", "TxtProfileSearchView", "BtnSetDefaultView"] },
        { "ProfileEditorView", ["TxtProfileNameEd", "TxtSettingsSearchEd", "SectionsWrapEd", "SidebarNavEd"] },
        { "SettingsView", ["SettingsWrap", "CmbLanguage", "TglAnimations", "TglExperimentalFeatures", "TxtSteamGridApiKey"] },
        { "HelpView", ["HelpPagesSidebar", "HelpContentArea", "HelpContentScrollViewer"] },
    };

    [Theory]
    [MemberData(nameof(Views))]
    public void ExtractedViewKeepsGamepadAndShellControlNames(string view, string[] names)
    {
        var xaml = View(Path.Combine("Presentation", view + ".axaml"));
        Assert.Contains($"x:Class=\"OptiscalerClient.Views.Presentation.{view}\"", xaml);
        foreach (var name in names)
            Assert.Contains($"Name=\"{name}\"", xaml);
    }

    [Fact]
    public void MainWindowIsAShellHostingTheFiveUserControls()
    {
        var xaml = View("MainWindow.axaml");
        foreach (var view in Views.Select(v => (string)v[0]!))
            Assert.Contains($"<presentation:{view} />", xaml);
        Assert.Contains("Name=\"NavGames\"", xaml);
        Assert.Contains("Name=\"NavProfiles\"", xaml);
        Assert.Contains("Name=\"NavSettings\"", xaml);
        Assert.Contains("Name=\"NavHelp\"", xaml);
        Assert.Contains("Name=\"ViewGames\"", View(Path.Combine("Presentation", "GamesView.axaml")));
        Assert.Contains("Name=\"ViewHelp\"", View(Path.Combine("Presentation", "HelpView.axaml")));
    }

    [Fact]
    public void AllGamepadNamedControlsRemainRegisteredInOneShellNameScope()
    {
        // Helpers resolve these by string name through the MainWindow name scope.
        var bridge = View(Path.Combine("Presentation", "ViewNameScopeBridge.cs"));
        Assert.Contains("GetLogicalDescendants().OfType<Control>()", bridge);
        Assert.Contains("NameScope.SetNameScope(window, scope)", bridge);

        var helperNames = new[]
        {
            "NavGames", "NavProfiles", "NavHelp", "NavSettings", "ViewGames", "ViewProfiles", "ViewSettings", "ViewHelp",
            "LstGames", "LstGamesGrid", "TxtSearch", "BtnScan", "BtnFilters", "BdFilterHideNoUpscaler",
            "BdFilterOnlyInstalled", "BdFilterOnlyFavorites", "BtnFastInstall",
        };
        var allViews = string.Concat(Views.Select(v => View(Path.Combine("Presentation", (string)v[0]! + ".axaml"))))
            + View("MainWindow.axaml");
        foreach (var name in helperNames)
            Assert.Contains($"Name=\"{name}\"", allViews);
    }

    [Fact]
    public void NavigationServiceVisitsAllFiveViewsInOrder()
    {
        var visited = new System.Collections.Generic.List<AppView>();
        INavigationService navigation = new NavigationService(visited.Add);
        Assert.Equal(AppView.Games, navigation.CurrentView);

        foreach (var view in new[]
                 {
                     AppView.Profiles, AppView.ProfileEditor, AppView.Settings, AppView.Help, AppView.Games,
                 })
        {
            navigation.Navigate(view);
            Assert.Equal(view, navigation.CurrentView);
        }
        Assert.Equal(new[] { AppView.Profiles, AppView.ProfileEditor, AppView.Settings, AppView.Help, AppView.Games }, visited);
    }

    [Fact]
    public void NavigationServiceRaisesViewChangedEvenWhenReSelectingCurrentView()
    {
        var changed = 0;
        var navigation = new NavigationService(_ => { });
        navigation.ViewChanged += (_, _) => changed++;
        navigation.Navigate(AppView.Games);
        navigation.Navigate(AppView.Games);
        Assert.Equal(2, changed);
    }

    [Fact]
    public void ExtractedPresentersExposeTheExpectedSeams()
    {
        var assembly = typeof(Phase3PresentationTests).Assembly;
        var app = assembly.GetReferencedAssemblies().Select(Assembly.Load).First(a => a.GetType("OptiscalerClient.Views.Presentation.BulkInstallOrchestrator") != null);

        Assert.NotNull(app.GetType("OptiscalerClient.Views.Presentation.ManageGamePresenter"));
        Assert.NotNull(app.GetType("OptiscalerClient.Views.Presentation.IManageGameHost"));
        Assert.NotNull(app.GetType("OptiscalerClient.Views.Presentation.IBulkInstallHost"));
        Assert.NotNull(app.GetType("OptiscalerClient.Views.Presentation.BulkProgress"));

        var orchestrator = app.GetType("OptiscalerClient.Views.Presentation.BulkInstallOrchestrator")!;
        var run = orchestrator.GetMethod("RunAsync");
        Assert.NotNull(run);
        Assert.True(typeof(System.Threading.Tasks.Task).IsAssignableFrom(run!.ReturnType));
        Assert.Single(run.GetParameters());
        Assert.Contains("IProgress", run.GetParameters()[0].ParameterType.Name);

        var presenter = app.GetType("OptiscalerClient.Views.Presentation.ManageGamePresenter")!;
        Assert.NotNull(presenter.GetMethod("RunAsync"));
        Assert.NotNull(presenter.GetProperty("IsRunning"));
        Assert.NotNull(typeof(INavigationService).GetMethod("Navigate"));
        Assert.NotNull(typeof(NavigationService).GetEvent("ViewChanged"));
    }

    [Fact]
    public void FacadeCodeBehindFilesStayUnderThePhase3SizeBudget()
    {
        var touched = new[]
        {
            "MainWindow.axaml.cs", "ManageGameWindow.axaml.cs", "BulkInstallWindow.axaml.cs",
        };
        foreach (var file in touched)
        {
            var lines = File.ReadAllLines(Path.Combine(SourceRoot, "Views", file)).Length;
            Assert.True(lines < 1500, $"{file} is {lines} lines; expected fewer than 1500.");
        }
    }
}
