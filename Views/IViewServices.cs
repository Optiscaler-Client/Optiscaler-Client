// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Services;
using OptiscalerClient.Views.Presentation;

namespace OptiscalerClient.Views;

/// <summary>
/// Injectable service bundle for windows and presenters. Production code resolves the shared
/// <see cref="AppViewServices.Default"/> composition root; tests can supply a fake to observe or
/// replace any collaborator without constructing real services from a window.
/// </summary>
public interface IViewServices
{
    ComponentManagementService Components { get; }
    GameInstallationService Installations { get; }
    FrameGenerationConfigurationService FrameGeneration { get; }
    ProfileManagementService Profiles { get; }
    BackupStoreService Backups { get; }
    CompatibilityListService CompatibilityList { get; }
    RenodxModsService RenodxMods { get; }
    DlssNrLinuxWrapperService DlssNrLinuxWrapper { get; }
    AmdNrBridgeService AmdNrBridge { get; }
    GameAnalyzerService Analyzer { get; }
    HelpPageService HelpPages { get; }
    GameScannerService Scanner { get; }
    GamePersistenceService Persistence { get; }
    DlssgSm86PackageService DlssgSm86Packages { get; }

    /// <summary>Fresh DLSS-NR service wired with the View dialog/localization seams.</summary>
    DlssNrOnAmdService CreateDlssNrService();

    /// <summary>Metadata lookups stay per-window (fresh cover-cache state).</summary>
    GameMetadataService CreateMetadataService();

    AppUpdateService CreateAppUpdateService();

    StartupMigrationService CreateStartupMigrationService();

    INavigationService CreateNavigationService(Action<AppView> applyView);
}
