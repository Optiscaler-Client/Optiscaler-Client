// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Services;
using OptiscalerClient.Services.DlssNr;
using OptiscalerClient.Views.Presentation;

namespace OptiscalerClient.Views;

/// <summary>
/// View-side half of the composition root. <see cref="AppServices"/> stays free of Avalonia types;
/// this class owns the UI implementations of the interfaces the DLSS-NR services declare and hands
/// out service instances wired to them, so no window constructs a headless service any more.
/// </summary>
public static class AppViewServices
{
    private static readonly Lazy<IDialogService> _dialogs = new(() => new ViewDialogService());
    private static readonly Lazy<ILocalizationService> _localization = new(() => new ResourceLocalizationService());
    private static readonly Lazy<IPlatformCapabilities> _platform =
        new(() => PlatformServiceFactory.CreatePlatformCapabilities());

    public static IDialogService Dialogs => _dialogs.Value;

    public static ILocalizationService Localization => _localization.Value;

    public static IPlatformCapabilities Platform => _platform.Value;

    /// <summary>Creates a DLSS-NR service with the real View dialog/localization seams.</summary>
    public static DlssNrOnAmdService CreateDlssNrService() =>
        new(Dialogs, Localization, new PlatformGuard());

    /// <summary>Default view-service bundle used when no test double is injected.</summary>
    public static IViewServices Default { get; } = new DefaultViewServices();
}

/// <summary>
/// Production <see cref="IViewServices"/>: delegates shared singletons to
/// <see cref="AppServices"/> and constructs fresh per-window services with the real View seams.
/// </summary>
public sealed class DefaultViewServices : IViewServices
{
    public ComponentManagementService Components => AppServices.Components;
    public GameInstallationService Installations => AppServices.Installations;
    public FrameGenerationConfigurationService FrameGeneration => AppServices.FrameGeneration;
    public ProfileManagementService Profiles => AppServices.Profiles;
    public BackupStoreService Backups => AppServices.Backups;
    public CompatibilityListService CompatibilityList => AppServices.CompatibilityList;
    public RenodxModsService RenodxMods => AppServices.RenodxMods;
    public DlssNrLinuxWrapperService DlssNrLinuxWrapper => AppServices.DlssNrLinux;
    public AmdNrBridgeService AmdNrBridge => AppServices.AmdNrBridge;
    public GameAnalyzerService Analyzer => AppServices.Analyzer;
    public HelpPageService HelpPages => AppServices.HelpPages;
    public GameScannerService Scanner => AppServices.Scanner;
    public GamePersistenceService Persistence => AppServices.Persistence;
    public DlssgSm86PackageService DlssgSm86Packages => AppServices.DlssgSm86Packages;

    public DlssNrOnAmdService CreateDlssNrService() => AppViewServices.CreateDlssNrService();
    public GameMetadataService CreateMetadataService() => AppServices.CreateMetadataService();
    public AppUpdateService CreateAppUpdateService() => AppServices.CreateAppUpdateService();
    public StartupMigrationService CreateStartupMigrationService() => AppServices.CreateStartupMigrationService();
    public INavigationService CreateNavigationService(Action<AppView> applyView) => new NavigationService(applyView);
}
