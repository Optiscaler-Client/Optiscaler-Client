// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using OptiscalerClient.Services;
using OptiscalerClient.Views;
using OptiscalerClient.Views.Presentation;
using Xunit;

namespace OptiscalerClient.AppTests;

/// <summary>
/// Guards the view-side service locator cleanup: windows and presenters receive their services
/// through <see cref="IViewServices"/> (defaulting to <see cref="AppViewServices.Default"/>), and
/// production Views never construct a service directly outside the view-implementation glue.
/// </summary>
public sealed class ViewServiceInjectionTests
{
    // Direct `new SomethingService(...)` including qualified names like `new Services.FooService(`.
    private static readonly Regex DirectServiceConstruction = new(
        @"\bnew\s+(?:[A-Za-z_][A-Za-z0-9_]*\.)*(?:[A-Za-z_][A-Za-z0-9_]*)?Service\s*\(",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // View-owned implementation classes (dialog/localization/navigation adapters) live in these
    // two composition files; they are the adapters themselves, not domain service construction
    // inside windows.
    private static readonly string[] AllowedImplementationFiles =
    {
        "Views/AppViewServices.cs",
        "Views/DlssNrViewServices.cs",
    };

    private sealed class FakeViewServices : IViewServices
    {
        private readonly IViewServices _fallback = AppViewServices.Default;
        public List<string> Accessed { get; } = new();

        public ComponentManagementService Components { get { Accessed.Add(nameof(Components)); return _fallback.Components; } }
        public GameInstallationService Installations { get { Accessed.Add(nameof(Installations)); return _fallback.Installations; } }
        public FrameGenerationConfigurationService FrameGeneration { get { Accessed.Add(nameof(FrameGeneration)); return _fallback.FrameGeneration; } }
        public ProfileManagementService Profiles { get { Accessed.Add(nameof(Profiles)); return _fallback.Profiles; } }
        public BackupStoreService Backups { get { Accessed.Add(nameof(Backups)); return _fallback.Backups; } }
        public CompatibilityListService CompatibilityList { get { Accessed.Add(nameof(CompatibilityList)); return _fallback.CompatibilityList; } }
        public RenodxModsService RenodxMods { get { Accessed.Add(nameof(RenodxMods)); return _fallback.RenodxMods; } }
        public DlssNrLinuxWrapperService DlssNrLinuxWrapper { get { Accessed.Add(nameof(DlssNrLinuxWrapper)); return _fallback.DlssNrLinuxWrapper; } }
        public AmdNrBridgeService AmdNrBridge { get { Accessed.Add(nameof(AmdNrBridge)); return _fallback.AmdNrBridge; } }
        public GameAnalyzerService Analyzer { get { Accessed.Add(nameof(Analyzer)); return _fallback.Analyzer; } }
        public HelpPageService HelpPages { get { Accessed.Add(nameof(HelpPages)); return _fallback.HelpPages; } }
        public GameScannerService Scanner { get { Accessed.Add(nameof(Scanner)); return _fallback.Scanner; } }
        public GamePersistenceService Persistence { get { Accessed.Add(nameof(Persistence)); return _fallback.Persistence; } }
        public DlssgSm86PackageService DlssgSm86Packages { get { Accessed.Add(nameof(DlssgSm86Packages)); return _fallback.DlssgSm86Packages; } }

        public int DlssNrCreations { get; private set; }
        public DlssNrOnAmdService CreateDlssNrService() { DlssNrCreations++; return _fallback.CreateDlssNrService(); }
        public GameMetadataService CreateMetadataService() { Accessed.Add(nameof(CreateMetadataService)); return _fallback.CreateMetadataService(); }
        public AppUpdateService CreateAppUpdateService() { Accessed.Add(nameof(CreateAppUpdateService)); return _fallback.CreateAppUpdateService(); }
        public StartupMigrationService CreateStartupMigrationService() { Accessed.Add(nameof(CreateStartupMigrationService)); return _fallback.CreateStartupMigrationService(); }
        public INavigationService CreateNavigationService(Action<AppView> applyView) { Accessed.Add(nameof(CreateNavigationService)); return _fallback.CreateNavigationService(applyView); }
    }

    [Fact]
    public void ProductionViews_DoNotConstructServicesDirectly()
    {
        var root = FindRepositoryRoot();
        var offenders = EnumerateViewSources(root)
            .Where(file => !AllowedImplementationFiles.Contains(
                Path.GetRelativePath(root, file).Replace('\\', '/'), StringComparer.OrdinalIgnoreCase))
            .SelectMany(file => File.ReadLines(file)
                .Select((line, index) => (line, number: index + 1))
                .Where(entry => DirectServiceConstruction.IsMatch(entry.line))
                .Select(entry => $"{Path.GetRelativePath(root, file).Replace('\\', '/')}:{entry.number}"))
            .ToArray();

        Assert.Empty(offenders);
    }

    [Fact]
    public void DefaultViewServices_DelegatesToTheSharedCompositionRoot()
    {
        Assert.Same(AppServices.Components, AppViewServices.Default.Components);
        Assert.Same(AppServices.Installations, AppViewServices.Default.Installations);
        Assert.Same(AppServices.FrameGeneration, AppViewServices.Default.FrameGeneration);
        Assert.Same(AppServices.Profiles, AppViewServices.Default.Profiles);
        Assert.Same(AppServices.Backups, AppViewServices.Default.Backups);
        Assert.Same(AppServices.CompatibilityList, AppViewServices.Default.CompatibilityList);
        Assert.Same(AppServices.RenodxMods, AppViewServices.Default.RenodxMods);
        Assert.Same(AppServices.Scanner, AppViewServices.Default.Scanner);
        Assert.Same(AppServices.Persistence, AppViewServices.Default.Persistence);
        Assert.Same(AppServices.HelpPages, AppViewServices.Default.HelpPages);
        Assert.Same(AppServices.DlssgSm86Packages, AppViewServices.Default.DlssgSm86Packages);
    }

    [Fact]
    public void PresentersAndOrchestrators_KeepInjectedViewServices()
    {
        IPlatformCapabilities capabilities = new FakeCapabilities();
        var host = DispatchProxy.Create<IManageGameHost, NoOpProxy>();
        var bulkHost = DispatchProxy.Create<IBulkInstallHost, NoOpProxy>();
        var fake = new FakeViewServices();

        var presenter = new ManageGamePresenter(host, capabilities, fake);
        var orchestrator = new BulkInstallOrchestrator(bulkHost, capabilities, fake);

        Assert.Same(fake, presenter.ViewServices);
        Assert.Same(fake, orchestrator.ViewServices);
        Assert.Same(AppViewServices.Default, new ManageGamePresenter(host, capabilities).ViewServices);
        Assert.Same(AppViewServices.Default, new BulkInstallOrchestrator(bulkHost, capabilities).ViewServices);
    }

    [Fact]
    public void FakeViewServices_SatisfiesFactoriesUsedByWindows()
    {
        var fake = new FakeViewServices();

        Assert.NotNull(fake.CreateDlssNrService());
        Assert.Equal(1, fake.DlssNrCreations);
        Assert.NotNull(fake.CreateAppUpdateService());
        Assert.NotNull(fake.CreateStartupMigrationService());
        Assert.NotNull(fake.CreateMetadataService());
        Assert.NotNull(fake.CreateNavigationService(_ => { }));
        Assert.Contains(nameof(FakeViewServices.CreateNavigationService), fake.Accessed);
    }

    [Fact]
    public void RefactoredWindows_ExposeViewServicesInjectionPoints()
    {
        AssertCtorHasViewServices(typeof(MainWindow), typeof(IGpuDetectionService));
        AssertCtorHasViewServices(typeof(ManageGameWindow));
        AssertCtorHasViewServices(typeof(BulkInstallWindow));
        AssertCtorHasViewServices(typeof(CacheManagementWindow));
        AssertCtorHasViewServices(typeof(ManageDefaultVersionsWindow));
        AssertCtorHasViewServices(typeof(DlssNrOnAmdWizardWindow));
        AssertCtorHasViewServices(typeof(FrameGenerationSettingsWindow));
        AssertCtorHasViewServices(typeof(AddRenodxAddonWindow));
    }

    private static void AssertCtorHasViewServices(Type type, params Type[] otherParameterTypes)
    {
        var candidate = type.GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .FirstOrDefault(ctor =>
            {
                var parameters = ctor.GetParameters();
                if (!parameters.Any(p => p.ParameterType == typeof(IViewServices)))
                    return false;
                return otherParameterTypes.All(t => parameters.Any(p => p.ParameterType == t));
            });
        Assert.True(candidate != null, $"{type.Name} should expose a constructor accepting IViewServices.");
    }

    private sealed class FakeCapabilities : IPlatformCapabilities
    {
        public bool SupportsXbox => false;
        public bool SupportsLutris => false;
        public bool SupportsDlssNrOnAmd => false;
        public bool SupportsAmdNrBridge => false;
        public bool SupportsDefenderExclusion => false;
        public bool SupportsDesktopIntegration => false;
    }

    private static IEnumerable<string> EnumerateViewSources(string root)
    {
        var views = Path.Combine(root, "Views");
        foreach (var file in Directory.EnumerateFiles(views, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.Contains("/bin/", StringComparison.OrdinalIgnoreCase) ||
                relative.Contains("/obj/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            yield return file;
        }
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "OptiscalerClient.csproj")) &&
                Directory.Exists(Path.Combine(dir.FullName, "Views")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate the repository root from " + AppContext.BaseDirectory);
    }
}
