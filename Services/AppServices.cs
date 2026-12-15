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

namespace OptiscalerClient.Services;

/// <summary>
/// Composition root: every accessor hands out the same lazily created instance for the whole
/// process. Before this existed, windows constructed these services on demand (37 times for
/// ComponentManagementService alone), reloading ten caches per construction and risking races
/// with in-flight installs. Construction stays lazy so Program.cs can read the config before
/// Avalonia starts, and no UI type is referenced here. GameMetadataService deliberately stays
/// per-window (fresh cover-cache state); only its network client and diagnostic sink are shared.
/// Call sites in Views files outside this phase still construct their own services and keep their
/// original fresh-instance lifetime.
/// </summary>
public static class AppServices
{
    private static readonly Lazy<ComponentManagementService> _components =
        new(() => new ComponentManagementService());
    private static readonly Lazy<GameInstallationService> _installations =
        new(() => new GameInstallationService());
    private static readonly Lazy<FrameGenerationConfigurationService> _frameGeneration =
        new(() => new FrameGenerationConfigurationService());
    private static readonly Lazy<GameAnalyzerService> _analyzer =
        new(() => new GameAnalyzerService());
    private static readonly Lazy<ProfileManagementService> _profiles =
        new(() => new ProfileManagementService());
    private static readonly Lazy<BackupStoreService> _backups =
        new(() => new BackupStoreService());
    private static readonly Lazy<CompatibilityListService> _compatibility =
        new(() => new CompatibilityListService());
    private static readonly Lazy<RenodxModsService> _renodx =
        new(() => new RenodxModsService());
    private static readonly Lazy<DlssNrOnAmdService> _dlssNrOnAmd =
        new(() => new DlssNrOnAmdService());
    private static readonly Lazy<DlssNrLinuxWrapperService> _dlssNrLinux =
        new(() => new DlssNrLinuxWrapperService());
    private static readonly Lazy<AmdNrBridgeService> _amdNrBridge =
        new(() => new AmdNrBridgeService());
    private static readonly Lazy<GameIconCoverService> _iconCovers =
        new(() => new GameIconCoverService());
    private static readonly Lazy<LauncherCoverLocator> _launcherCovers =
        new(() => new LauncherCoverLocator());
    private static readonly Lazy<INetworkClientFactory> _networkClientFactory =
        new(() => OptiscalerClient.Services.NetworkService.ClientFactory);

    // One shared sink instance for the whole process. Services capture this forwarder, not the
    // current target, so wiring the debug window after a service was constructed still works.
    private static readonly ForwardingDiagnosticSink _diagnostics = new();

    /// <summary>Current diagnostic sink. Discards messages until the app wires its adapter.</summary>
    public static IDiagnosticSink Diagnostics => _diagnostics;

    /// <summary>Wires the UI adapter once at startup and forwards it to the static seams.</summary>
    public static void UseDiagnostics(IDiagnosticSink sink)
    {
        var target = sink ?? NullDiagnosticSink.Instance;
        _diagnostics.Target = target;
        OptiscalerClient.Services.NetworkService.SetDiagnosticSink(_diagnostics);
        ServiceLog.Use(target.Log, target.Log);
    }

    public static ComponentManagementService Components => _components.Value;

    public static GameInstallationService Installations => _installations.Value;

    public static FrameGenerationConfigurationService FrameGeneration => _frameGeneration.Value;

    /// <summary>Shared analyzer. Its cache is static, but one instance keeps collaborators stable.</summary>
    public static GameAnalyzerService Analyzer => _analyzer.Value;

    public static ProfileManagementService Profiles => _profiles.Value;

    public static BackupStoreService Backups => _backups.Value;

    public static CompatibilityListService CompatibilityList => _compatibility.Value;

    public static RenodxModsService RenodxMods => _renodx.Value;

    public static DlssNrOnAmdService DlssNrOnAmd => _dlssNrOnAmd.Value;

    public static DlssNrLinuxWrapperService DlssNrLinux => _dlssNrLinux.Value;

    public static AmdNrBridgeService AmdNrBridge => _amdNrBridge.Value;

    public static GameIconCoverService IconCovers => _iconCovers.Value;

    public static LauncherCoverLocator LauncherCovers => _launcherCovers.Value;

    /// <summary>Exclusion rules are config-path scoped, so the scanner asks the composition root
    /// to build it instead of constructing a service from another service.</summary>
    public static ExclusionService CreateExclusions(string configPath) => new(configPath);

    /// <summary>Stateless cleaner for static helpers that have no instance collaborators.</summary>
    public static Installation.ResidualArtifactCleaner CreateResidualCleaner() => new();

    public static INetworkClientFactory NetworkClientFactory => _networkClientFactory.Value;

    /// <summary>
    /// NetworkService itself is a static API used by many untouched call sites; this alias is its
    /// injectable, singleton factory seam for new code.
    /// </summary>
    public static INetworkClientFactory NetworkService => NetworkClientFactory;
}
