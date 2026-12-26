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
