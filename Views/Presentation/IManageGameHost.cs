using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using OptiscalerClient.Models;
using OptiscalerClient.Services;

namespace OptiscalerClient.Views.Presentation;

/// <summary>Window services required by <see cref="ManageGamePresenter"/>.</summary>
public interface IManageGameHost
{
    Window Owner { get; }
    Game Game { get; }
    DlssNrOnAmdService DlssNr { get; }
    IGpuDetectionService? Gpu { get; }
    HashSet<string> CustomVersions { get; }
    List<string>? PreInstallCleanupSelectedFiles { get; set; }
    ComponentManagementService Components { get; }
    GameInstallationService Installations { get; }
    FrameGenerationConfigurationService FrameGeneration { get; }
    IStorageProvider StorageProvider { get; }
    T? FindControl<T>(string name) where T : Control;
    string String(string key, string fallback);
    void UpdateStatus();
    Task ShowToastAsync(string message);
    Task ExecuteDllSwapAsync(bool isManualMode, string? extrasVersion, string? gameDir = null);
    Task<bool> ConfirmAntiCheatRiskAsync();
    bool IsOptiScalerNoneSelected();
    string? ResolveDanielModGameDir();
    Task<bool> UninstallLinuxForkAsync(string gameDir);
    Task<(bool Success, string? GameDir)> ExecuteLinuxWrapperInstallAsync(bool isModeB, bool isManualMode);
    Task<bool> PrepareAmdNrBridgeVersionAsync();
    Task<string?> DownloadAndStageDanielModAsync(string version);
    Task CancelStagedDanielModInstallAsync(bool requiresElevation = false);
    Task<bool> RunDanielModAutoInstallAsync(bool isModeB);
    void SetOptiScalerControlsLocked(bool locked);
    Task ExecuteHelixSRInstallAsync(bool isManualMode);
    bool HasDlssgSm86PendingInstall();
    Task RunDlssgSm86StandaloneInstallAsync(bool isManualMode);
    Task<string> ShowCorruptInstallWarningAsync();
    Task<bool> RemoveDeselectedDlssgSm86Async();
    bool NeedsScan { get; set; }
    string ResolveRenodxGameKey();
    bool IsReshadeInstalledForGame(string? gameDir);
    Task<System.Collections.Generic.List<string>?> ShowFsr4SwapSelectionAsync(System.Collections.Generic.List<(string FileName, string EffectLabel, bool ExistsAtDestination)> options);
    Task<bool> RunDlssgSm86InstallStepAsync(string? targetDirectory, bool showToast);
    Task<bool> ApplyAmdNrBridgeAfterIniWriteAsync(string gameDir);
    void LoadComponents();
}
