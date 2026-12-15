using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Views;

namespace OptiscalerClient.Views.Presentation;

/// <summary>Progress reported while the bulk install orchestrator runs.</summary>
public sealed record BulkProgress(int Completed, int Total, string Status, double Percent);

/// <summary>Everything the bulk-install flow needs from its window.</summary>
public interface IBulkInstallHost
{
    Window Owner { get; }
    ComponentManagementService Components { get; }
    GameInstallationService Installations { get; }
    IGpuDetectionService? Gpu { get; }
    DlssNrOnAmdService DlssNr { get; }
    GameFrameGenerationSettings FrameGeneration { get; }
    GameOutputUpscalerSettings OutputUpscaler { get; }
    GameUpscalingQualitySettings UpscalingQuality { get; }
    IReadOnlyList<BulkGameItem> Games { get; }
    string? SetupNrMode { get; }
    bool IsInstalling { get; set; }
    T? FindControl<T>(string name) where T : Control;
    string String(string key, string fallback);
    void RefreshSelection();
    void Close();
    Task RunBulkDllSwapAsync(List<BulkGameItem> games, string version);
    GameFrameGenerationSettings CloneFrameGenerationSettings(GameFrameGenerationSettings source);
}

/// <summary>Batch install orchestrator extracted from BulkInstallWindow.BtnInstall_Click.</summary>
public sealed class BulkInstallOrchestrator
{
    private readonly IBulkInstallHost Host;
    private readonly IPlatformCapabilities _platform;

    public BulkInstallOrchestrator(IBulkInstallHost host, IPlatformCapabilities? platform = null)
    {
        Host = host ?? throw new ArgumentNullException(nameof(host));
        _platform = platform ?? PlatformServiceFactory.CreatePlatformCapabilities();
    }

    /// <summary>The capability instance driving this orchestrator's platform branches.</summary>
    public IPlatformCapabilities Platform => _platform;

    public async Task RunAsync(IProgress<BulkProgress>? progress = null)
    {
        var s = new BulkRunState();
        if (!await PrepareAsync(progress, s)) return;
        await RunInstallLoopAsync(progress, s);
        await FinishAsync(s);
    }

    private async Task<bool> PrepareAsync(IProgress<BulkProgress>? progress, BulkRunState s)
    {
        if (!await PrepareSelectionsAsync(progress, s)) return false;
        PrepareInstallSession(s);
        return await DownloadSharedComponentsAsync(s);
    }

    private async Task<bool> PrepareSelectionsAsync(IProgress<BulkProgress>? progress, BulkRunState s)
    {
        if (s.selectedGames.Count == 0) return false;
        progress?.Report(new BulkProgress(0, s.selectedGames.Count, "Preparing bulk install...", 0));

        // Anti-cheat games need an explicit choice: skip them (default) or accept the ban risk.
        // Install/Cancel stay locked during the (async) scan: closing the window mid-scan used to let
        // Host.Owner handler carry on and install into games from a window that no longer existed.
        s.btnInstallScan =  Host.FindControl<Button>("BtnInstall");
        s.btnCancelScan =  Host.FindControl<Button>("BtnCancel");
        Host.IsInstalling = true;
        if (s.btnInstallScan != null) s.btnInstallScan.IsEnabled = false;
        if (s.btnCancelScan != null) s.btnCancelScan.IsEnabled = false;
        try
        {
            s.antiCheatGames = await Task.Run(() => s.selectedGames.Where(g => AntiCheatHelper.IsPresent(g.Game.InstallPath)).ToList());
        }
        finally
        {
            Host.IsInstalling = false;
            if (s.btnCancelScan != null) s.btnCancelScan.IsEnabled = true;
            Host.RefreshSelection();
        }
        if (s.antiCheatGames.Count > 0)
        {
            var antiCheatDialog = new ConfirmDialog(Host.Owner,
                Host.String("TxtAntiCheatTitle", "Anti-cheat detected"),
                string.Format(Host.String("TxtAntiCheatBulkMsg",
                    "These games use anti-cheat protection:\n\n{0}\n\nInjecting OptiScaler or swapping DLLs can get your account banned in online modes."),
                    string.Join("\n", s.antiCheatGames.Select(g => $"• {g.Name}"))),
                confirmText: Host.String("TxtAntiCheatSkipGames", "Skip these games"),
                thirdButtonText: Host.String("TxtAntiCheatInstallAnyway", "Install anyway"));
            if (await antiCheatDialog.ShowDialog<bool>(Host.Owner))
            {
                foreach (var g in s.antiCheatGames) g.IsSelected = false;
                s.selectedGames = s.selectedGames.Except(s.antiCheatGames).ToList();
                if (s.selectedGames.Count == 0) return false;
            }
            else if (!antiCheatDialog.ThirdButtonClicked)
            {
                return false;
            }
        }

        s.cmbOptiVersion =  Host.FindControl<ComboBox>("CmbOptiVersion");
        s.cmbInjectionMethod =  Host.FindControl<ComboBox>("CmbInjectionMethod");
        s.cmbExtrasVersion =  Host.FindControl<ComboBox>("CmbExtrasVersion");
        s.cmbOptiPatcher =  Host.FindControl<ComboBox>("CmbOptiPatcherVersion");
        s.cmbFakenvapiVersion =  Host.FindControl<ComboBox>("CmbFakenvapiVersion");
        s.cmbNukemFGVersion =  Host.FindControl<ComboBox>("CmbNukemFGVersion");
        s.cmbProfile =  Host.FindControl<ComboBox>("CmbProfile");

        if (s.cmbOptiVersion?.SelectedItem is not ComboBoxItem selectedItem) return false;

        // ── Setup NR (AMD DLSS Neural Rendering) ────────────────────────────────────
        // "daniel-and-opti" installs the batch's selected OptiScaler s.version like any other game,
        // then AMD-NR-bridge (the s.version pinned in Settings, else the latest) on top of it.
        s.setupNrMode =  Host.SetupNrMode;
        s.selectedDanielVersion =  (Host.FindControl<ComboBox>("CmbDlssNrDanielVersion")?.SelectedItem as ComboBoxItem)?.Tag?.ToString();

        s.version =  selectedItem.Tag?.ToString() ?? "";

        // Fakenvapi: read s.version from combobox
        s.selectedFakenvapiItem =  s.cmbFakenvapiVersion?.SelectedItem as ComboBoxItem;
        s.selectedFakenvapiVersion =  s.selectedFakenvapiItem?.Tag?.ToString();
        s.installFakenvapi =  !string.IsNullOrEmpty(s.selectedFakenvapiVersion) &&
                                !s.selectedFakenvapiVersion.Equals("none", StringComparison.OrdinalIgnoreCase) &&
                                s.selectedFakenvapiVersion != "__manage__";

        // NukemFG: read s.version from combobox
        s.selectedNukemFGItem =  s.cmbNukemFGVersion?.SelectedItem as ComboBoxItem;
        s.selectedNukemFGVersion =  s.selectedNukemFGItem?.Tag?.ToString();
        s.installNukemFG =  !string.IsNullOrEmpty(s.selectedNukemFGVersion) &&
                              !s.selectedNukemFGVersion.Equals("none", StringComparison.OrdinalIgnoreCase) &&
                              s.selectedNukemFGVersion != "__manage__";

        // Get injection method
        s.injectionItem =  s.cmbInjectionMethod?.SelectedItem as ComboBoxItem;
        s.injectionMethod =  s.injectionItem?.Tag?.ToString() ?? "dxgi.dll";

        // Get selected Extras (FSR 4 Swap) s.version
        s.selectedExtrasItem =  s.cmbExtrasVersion?.SelectedItem as ComboBoxItem;
        s.selectedExtrasVersion =  s.selectedExtrasItem?.Tag?.ToString();
        s.injectExtras =  !string.IsNullOrEmpty(s.selectedExtrasVersion) &&
                            !s.selectedExtrasVersion.Equals("none", StringComparison.OrdinalIgnoreCase);
        s.selectedExtrasNeedsInt8Fallback =  s.injectExtras && Host.Components.UsesLegacyFsr4Int8Fallback(s.selectedExtrasVersion!);

        // ── DLL-swap mode: OptiScaler s.version is "None" ─────────────────────────────
        // Ignores the normal batch install flow entirely (profile, injection method, Fakenvapi,
        // NukemFG, OptiPatcher — none of that applies to a bare DLL swap). Mirrors ManageGameWindow's
        // ExecuteDllSwapAsync, just looped per selected game with auto-detection only (no per-game
        // manual file picker in a batch context).
        // Skipped under Setup NR "Mod only": every other option is locked there, including a stale
        // "None" left in the s.version combo — that mode installs danielblnc's standalone mod and
        // nothing else, handled per game inside the loop below.
        if (s.setupNrMode != "daniel-only" && string.Equals(s.version, "none", StringComparison.OrdinalIgnoreCase))
        {
            if (!s.injectExtras)
            {
                await new ConfirmDialog(Host.Owner, "Nothing to install",
                    "Select an OptiScaler s.version or an FSR 4 Swap s.version before installing.").ShowDialog<object>(Host.Owner);
                return false;
            }

            await Host.RunBulkDllSwapAsync(s.selectedGames, s.selectedExtrasVersion!);
            return false;
        }
        return true;
    }

    private void PrepareInstallSession(BulkRunState s)
    {
        // Get selected OptiPatcher s.version
        s.selectedOptiPatcherItem =  s.cmbOptiPatcher?.SelectedItem as ComboBoxItem;
        s.selectedOptiPatcherVersion =  s.selectedOptiPatcherItem?.Tag?.ToString();
        s.installOptiPatcher =  !string.IsNullOrEmpty(s.selectedOptiPatcherVersion) &&
                                  !s.selectedOptiPatcherVersion.Equals("none", StringComparison.OrdinalIgnoreCase);

        // Get selected profile
        s.selectedProfile =  null;
        if (s.cmbProfile?.SelectedItem is ComboBoxItem profileItem && profileItem.Tag is OptiScalerProfile prof)
            s.selectedProfile = prof;

        // DXGI Spoofing override, shared by the whole batch — same values ManageGameWindow's
        // per-game selector produces; "auto" is a real, valid ini value, so it's a no-op there.
        s.cmbSpoofing =  Host.FindControl<ComboBox>("CmbSpoofing");
        s.selectedSpoofing =  (s.cmbSpoofing?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "auto";

        // RenoDX (experimental, opt-in): "auto" resolves a different addon per game below.
        s.cmbRenodx =  Host.FindControl<ComboBox>("CmbRenodxVersion");
        s.renodxRequested =  Host.Components.Config.ShowExperimentalFeatures &&
            string.Equals((s.cmbRenodx?.SelectedItem as ComboBoxItem)?.Tag?.ToString(), "auto", StringComparison.OrdinalIgnoreCase);
        s.renodxModsService =  s.renodxRequested ? new RenodxModsService() : null;

        Host.IsInstalling = true;

        s.btnInstall =  Host.FindControl<Button>("BtnInstall");
        s.btnCancel =  Host.FindControl<Button>("BtnCancel");
        s.progressSection =  Host.FindControl<Border>("ProgressSection");
        s.txtProgressStatus =  Host.FindControl<TextBlock>("TxtProgressStatus");
        s.txtProgressCount =  Host.FindControl<TextBlock>("TxtProgressCount");
        s.progressBar =  Host.FindControl<ProgressBar>("ProgressBar");

        if (s.btnInstall != null) s.btnInstall.IsEnabled = false;
        if (s.btnCancel != null) s.btnCancel.IsEnabled = false;
        if (s.progressSection != null) s.progressSection.IsVisible = true;

        s.totalGames =  s.selectedGames.Count;
        s.currentGame =  0;

        // AMD DLSS Neural Rendering ("Setup NR") — read from Host.Owner window's own selector, seeded
        // from the Settings default. Per-game (each needs its own gameDir/manifest), but
        // nvngx_dlssnr.dll is a single machine-wide file: if the user declines that one prompt for
        // the first game that needs it, don't keep re-showing it for every other game in Host.Owner batch.
        s.dlssNrService =  Host.DlssNr;
        s.nvngxDeclinedThisBatch =  false;

        // Same machine for the whole batch, so resolve Host.Owner once rather than per game.
        s.preferredGpuForFsr4 =  GpuSelectionHelper.GetPreferredGpu(Host.Gpu, Host.Components.Config.DefaultGpuId);
        s.isRdna4ForFsr4 =  GpuSelectionHelper.IsRdna4(s.preferredGpuForFsr4);
        s.isRdna2ForFsr4 =  GpuSelectionHelper.IsRdna2(s.preferredGpuForFsr4);
        // Streamline is no longer tied to "is Host.Owner a Nightly s.version" — it's tied to whether
        // the shared FG configuration actually needs it for at least one selected game (either
        // FGInput=dlssg or FGOutput=dlssg). s.isNightlyChannel is kept separately only for the
        // Fakenvapi-bundling quirk of Nightly packages. Per-game need is re-checked inside the
        // loop below, since capabilities (and therefore Auto resolution) can differ per game.
        s.isNightlyChannel =  Host.Components.IsNightlyOptiScalerVersion(s.version);
        s.fgConfigService =  new FrameGenerationConfigurationService();
        s.installStreamline =  s.selectedGames.Any(item =>
            s.fgConfigService.RequiresStreamline(Host.FrameGeneration, s.fgConfigService.DetectCapabilities(item.Game, s.preferredGpuForFsr4), s.version));
        s.mfgWithEnabler =  Host.FrameGeneration.Output == FrameGenerationOutput.DlssG &&
            Host.FrameGeneration.NvngxReplacement is FrameGenerationNvngxReplacement.Arturs or FrameGenerationNvngxReplacement.Combo;
        // XeFGUnlock.asi is installed whenever XeFg output is selected, regardless of multiplier.
        s.installXeFGUnlock =  Host.FrameGeneration.Output == FrameGenerationOutput.XeFg;
        s.streamlineCacheDir =  string.Empty;
        s.dlssEnablerCacheDir =  string.Empty;
        s.nightlyFakenvapiCacheDir =  null;

    }

    private async Task<bool> DownloadSharedComponentsAsync(BulkRunState s)
    {
        if (s.installStreamline)
        {
            try
            {
                var streamlineVersion = Host.FrameGeneration.StreamlineVersion;
                if (string.IsNullOrEmpty(streamlineVersion))
                    streamlineVersion = Host.Components.LatestStreamlineVersion;
                if (s.progressBar != null) s.progressBar.IsIndeterminate = true;
                s.streamlineCacheDir = await Host.Components.DownloadStreamlineAsync(streamlineVersion ?? "");
            }
            catch (Exception ex)
            {
                Host.IsInstalling = false;
                if (s.progressBar != null) s.progressBar.IsIndeterminate = false;
                if (s.progressSection != null) s.progressSection.IsVisible = false;
                if (s.btnInstall != null) s.btnInstall.IsEnabled = true;
                if (s.btnCancel != null) s.btnCancel.IsEnabled = true;
                await new ConfirmDialog(Host.Owner, "Error", ex.Message, isAlert: true).ShowDialog<bool>(Host.Owner);
                return false;
            }
        }

        if (s.mfgWithEnabler)
        {
            var enablerVersion = Host.FrameGeneration.DlssEnablerVersion;
            if (string.IsNullOrEmpty(enablerVersion))
            {
                Host.IsInstalling = false;
                if (s.progressSection != null) s.progressSection.IsVisible = false;
                if (s.btnInstall != null) s.btnInstall.IsEnabled = true;
                if (s.btnCancel != null) s.btnCancel.IsEnabled = true;
                await new ConfirmDialog(Host.Owner, "Error",
                    "No DLSS Enabler s.version selected. Configure Frame Generation before installing.", isAlert: true).ShowDialog<bool>(Host.Owner);
                return false;
            }

            if (ComponentManagementService.IsDlssEnablerMirrorTag(enablerVersion))
            {
                var mirrorVersion = ComponentManagementService.StripDlssEnablerMirrorTag(enablerVersion);
                s.dlssEnablerCacheDir = Host.Components.GetDlssEnablerMirrorCachePath(mirrorVersion);
                if (!Host.Components.IsDlssEnablerMirrorCached(mirrorVersion))
                {
                    try
                    {
                        if (s.txtProgressStatus != null) s.txtProgressStatus.Text = $"Downloading DLSS Enabler v{mirrorVersion}...";
                        if (s.progressBar != null) s.progressBar.IsIndeterminate = false;
                        var dlssEnablerProgress = new Progress<double>(p =>
                            Dispatcher.UIThread.Post(() => { if (s.progressBar != null) s.progressBar.Value = p; }));
                        s.dlssEnablerCacheDir = await Host.Components.DownloadDlssEnablerMirrorAsync(mirrorVersion, dlssEnablerProgress);
                    }
                    catch (Exception ex)
                    {
                        Host.IsInstalling = false;
                        if (s.progressBar != null) s.progressBar.IsIndeterminate = false;
                        if (s.progressSection != null) s.progressSection.IsVisible = false;
                        if (s.btnInstall != null) s.btnInstall.IsEnabled = true;
                        if (s.btnCancel != null) s.btnCancel.IsEnabled = true;
                        await new ConfirmDialog(Host.Owner, "Error", ex.Message, isAlert: true).ShowDialog<bool>(Host.Owner);
                        return false;
                    }
                    finally
                    {
                        if (s.progressBar != null) s.progressBar.IsIndeterminate = false;
                    }
                }
            }
            else
            {
                s.dlssEnablerCacheDir = Host.Components.GetDlssEnablerCachePath(enablerVersion);
            }
        }

        s.iniFailedGames =  new List<string>();

        return true;
    }

    private async Task RunInstallLoopAsync(IProgress<BulkProgress>? progress, BulkRunState s)
    {
        s.iniFailedGames = new List<string>();
        s.failedGames = new List<string>();
        foreach (var gameItem in s.selectedGames)
        {
            s.currentGame++;
            progress?.Report(new BulkProgress(s.currentGame - 1, s.totalGames, $"Installing {gameItem.Name}...", (s.currentGame - 1) * 100.0 / s.totalGames));

            if (s.txtProgressStatus != null)
                s.txtProgressStatus.Text = $"Installing {gameItem.Name}...";

            if (s.txtProgressCount != null)
                s.txtProgressCount.Text = $"{s.currentGame} / {s.totalGames}";

            if (s.progressBar != null)
                s.progressBar.Value = (s.currentGame - 1) * 100.0 / s.totalGames;

            try
            {
                if (await ProcessGameAsync(s, gameItem)) continue;
            }
            catch (Exception ex)
            {
                DebugWindow.Log($"[BulkInstall] Failed to install {gameItem.Name}: {ex.Message}");
                s.failedGames.Add($"• {gameItem.Name}: {ex.Message}");
            }

            await Task.Delay(100); // Small delay between installations
        }

        progress?.Report(new BulkProgress(s.totalGames, s.totalGames, "Finished", 100));

        if (s.progressBar != null)
            s.progressBar.Value = 100;

        await Task.Delay(500);

        Host.IsInstalling = false;

        if (s.progressSection != null) s.progressSection.IsVisible = false;
        if (s.btnCancel != null) s.btnCancel.IsEnabled = true;

        Host.RefreshSelection();
        s.completedCount = s.totalGames - s.failedGames.Count;
    }

    private async Task<bool> ProcessGameAsync(BulkRunState s, BulkGameItem gameItem)
    {
        if (await PrepareGameInstallAsync(s, gameItem)) return true;
        await DownloadGameComponentsAsync(s, gameItem);
        await InstallGameComponentsAsync(s, gameItem);
        await FinalizeGameInstallAsync(s, gameItem);
        return false;
    }

    private async Task<bool> PrepareGameInstallAsync(BulkRunState s, BulkGameItem gameItem)
    {
            // Apply the common bulk FG configuration as a per-game copy. The installer
            // writes Host.Owner as the final, narrow INI override after the selected profile.
            gameItem.Game.FrameGenerationSettings = Host.CloneFrameGenerationSettings(Host.FrameGeneration);

            // Apply the shared output-upscaler selection as a per-game copy, same pattern as FG.
            gameItem.Game.OutputUpscalerSettings = new GameOutputUpscalerSettings { Backend = Host.OutputUpscaler.Backend };

            // Same for the shared upscaling-quality preset. Left null for "Game controlled"
            // so the installer skips the ratio patch entirely rather than writing a disable
            // over whatever the selected profile configured — matches MainWindow Quick Install.
            gameItem.Game.UpscalingQualitySettings = Host.UpscalingQuality.Preset == UpscalingQualityPreset.GameControlled
                ? null
                : new GameUpscalingQualitySettings
                {
                    Preset = Host.UpscalingQuality.Preset,
                    CustomRatio = Host.UpscalingQuality.CustomRatio
                };

            s.versionForGame =  s.version;
            s.injectionMethodForGame =  s.injectionMethod;
            s.bridgeForGame =  false;
            // ShowExperimentalFeatures is a separate switch from Host.Owner default's own AMD-only gate
            // in Settings — re-checked here so turning it off disables the default immediately
            // rather than only hiding the UI that configured it.
            if (Host.Components.Config.ShowExperimentalFeatures &&
                s.setupNrMode != "none" &&
                !gameItem.Game.IsDlssNrOnAmdInstalled &&
                !(s.nvngxDeclinedThisBatch && !s.dlssNrService.IsNvngxDlssNrCached()))
            {
                s.dlssNrResult =  await s.dlssNrService
                    .InstallForQuickPathAsync(Host.Owner, gameItem.Game, s.setupNrMode!, Host.Components,
                        danielVersionOverride: s.selectedDanielVersion);

                if (s.setupNrMode == "daniel-only")
                {
                    // Standalone mod, not compatible with OptiScaler — mirrors
                    // ManageGameWindow.ExecuteInstallAsync, which returns right after Mode A
                    // succeeds/fails instead of falling through to an OptiScaler/OptiPatcher
                    // install. Skip the rest of Host.Owner game's per-game install body entirely.
                    if (s.dlssNrResult == DlssNrOnAmdService.QuickPathResult.Success)
                    {
                        gameItem.IsInstalled = true;
                        gameItem.CanInstall = false;
                        gameItem.IsSelected = false;
                    }
                    else if (s.dlssNrResult == DlssNrOnAmdService.QuickPathResult.Failed)
                    {
                        DebugWindow.Log($"[BulkInstall] Failed to install danielblnc's mod for {gameItem.Name}.");
                    }
                    else if (s.dlssNrResult == DlssNrOnAmdService.QuickPathResult.Skipped && !s.dlssNrService.IsNvngxDlssNrCached())
                    {
                        s.nvngxDeclinedThisBatch = true;
                    }

                    await Task.Delay(100);
                    return true;
                }

                if (s.dlssNrResult == DlssNrOnAmdService.QuickPathResult.Success && s.setupNrMode == "daniel-and-opti")
                {
                    // "Mod + OptiScaler": dxgi.dll injection (danielblnc's own proxy always
                    // answers "dbghelp" — see DriveInstallerAsync), AMD-NR-bridge after the
                    // install — same as ManageGameWindow/MainWindow's Quick Install.
                    s.injectionMethodForGame = "dxgi.dll";
                    s.bridgeForGame = true;
                }
                else if (s.dlssNrResult == DlssNrOnAmdService.QuickPathResult.Skipped && !s.dlssNrService.IsNvngxDlssNrCached())
                {
                    s.nvngxDeclinedThisBatch = true;
                }
            }

            // Linux: a game that already had the mod gets OptiScaler next to it the same way.
            if (!_platform.IsWindows() && gameItem.Game.IsDlssNrOnAmdInstalled)
            {
                s.bridgeForGame = true;
                s.injectionMethodForGame = "dxgi.dll";
            }
        return false;
    }

    private async Task DownloadGameComponentsAsync(BulkRunState s, BulkGameItem gameItem)
    {

            // Download what isn't cached yet (both return the cached folder right away when it
            // is, so only the first game of the batch pays for it). The combos list every
            // published s.version, but Host.Owner used to install from the cache path only: any s.version
            // never downloaded before failed for every game with "Updates cache directory not found".
            s.downloadProgress =  new Progress<double>(p =>
                Dispatcher.UIThread.Post(() => { if (s.progressBar != null) { s.progressBar.IsIndeterminate = false; s.progressBar.Value = p; } }));
            if (s.txtProgressStatus != null)
                s.txtProgressStatus.Text = string.Format(Host.String("TxtInstallingFormat", "Downloading OptiScaler v{0}... {1}%"), s.versionForGame, 0);
            s.optiCacheDir =  await Host.Components.DownloadOptiScalerAsync(s.versionForGame, s.downloadProgress);
            s.installFakenvapiForGame =  s.installFakenvapi;
            s.fakeCacheDir =  s.installFakenvapiForGame
                ? await Host.Components.DownloadFakenvapiAsync(s.selectedFakenvapiVersion!, s.downloadProgress)
                : "";
            if (s.txtProgressStatus != null) s.txtProgressStatus.Text = $"Installing {gameItem.Name}...";
            if (s.progressBar != null) s.progressBar.Value = (s.currentGame - 1) * 100.0 / s.totalGames;
            s.nukemCacheDir =  s.installNukemFG
                ? Host.Components.GetNukemFGCachePath(s.selectedNukemFGVersion!)
                : "";

            if (s.isNightlyChannel)
            {
                var gameDir = Host.Installations.DetermineInstallDirectory(gameItem.Game);
                s.fakenvapiMissing =  string.IsNullOrWhiteSpace(gameDir) ||
                    !File.Exists(Path.Combine(gameDir, "fakenvapi.dll"));
                if (s.fakenvapiMissing)
                {
                    if (string.IsNullOrEmpty(s.nightlyFakenvapiCacheDir))
                    {
                        if (s.progressBar != null) s.progressBar.IsIndeterminate = true;
                        s.nightlyFakenvapiCacheDir = await Host.Components.DownloadLatestFakenvapiAsync();
                    }
                    s.installFakenvapiForGame = true;
                    s.fakeCacheDir = s.nightlyFakenvapiCacheDir;
                }
                else
                {
                    s.installFakenvapiForGame = false;
                    s.fakeCacheDir = string.Empty;
                }
            }

            // Re-checked per game: capabilities (and therefore Auto resolution) can differ
            // per game even though the FG configuration itself is shared across the batch.
            s.installStreamlineForGame =  s.fgConfigService.RequiresStreamline(
                gameItem.Game.FrameGenerationSettings!, s.fgConfigService.DetectCapabilities(gameItem.Game, s.preferredGpuForFsr4), s.version);

            // ── RenoDX (experimental, opt-in) ──────────────────────────────────
            // Per-game addon: resolved from Host.Owner game's own wiki entry, cache first then a
            // direct download. Unlike ManageGameWindow — which aborts the install behind a
            // modal when it can't be resolved or ReShade is missing — a batch just logs and
            // installs everything else for that game, same precedent as RunBulkDllSwapAsync.
            s.renodxAddonPath =  null;
            s.installRenodxForGame =  false;
            if (s.renodxRequested)
            {
                // Same key resolution as ManageGameWindow.ResolveRenodxGameKey: the wiki's own
                // game name when there's a match, the local title otherwise.
                s.renodxModsService!.TryGetForGame(gameItem.Game.Name, out var renodxEntry);
                var renodxGameKey = renodxEntry?.GameName ?? gameItem.Game.Name;

                s.renodxAddonPath = Host.Components.GetCachedRenodxAddonPath(renodxGameKey);
                if (string.IsNullOrEmpty(s.renodxAddonPath) && !string.IsNullOrEmpty(renodxEntry?.SnapshotUrl))
                {
                    try
                    {
                        if (s.txtProgressStatus != null) s.txtProgressStatus.Text = $"Downloading RenoDX addon for {gameItem.Name}...";
                        if (s.progressBar != null) s.progressBar.IsIndeterminate = true;
                        s.renodxAddonPath = await Host.Components.DownloadRenodxAddonAsync(
                            renodxEntry!.SnapshotUrl!, renodxGameKey, renodxEntry.GameName);
                    }
                    catch (Exception ex)
                    {
                        DebugWindow.Log($"[BulkInstall][RenoDX] Auto-download failed for {gameItem.Name}: {ex.Message}");
                        s.renodxAddonPath = null;
                    }
                    finally
                    {
                        if (s.progressBar != null) s.progressBar.IsIndeterminate = false;
                    }
                }

                if (string.IsNullOrEmpty(s.renodxAddonPath))
                {
                    DebugWindow.Log($"[BulkInstall][RenoDX] No addon available for {gameItem.Name} — installing without it.");
                }
                else if (!ManageGameWindow.IsReshadeInstalledForGame(Host.Installations.DetermineInstallDirectory(gameItem.Game)))
                {
                    // RenoDX needs ReShade already present; no per-game "proceed anyway"
                    // prompt makes sense in a batch, so skip just Host.Owner component.
                    DebugWindow.Log($"[BulkInstall][RenoDX] ReShade not detected for {gameItem.Name} — installing without RenoDX.");
                    s.renodxAddonPath = null;
                }
                else
                {
                    s.installRenodxForGame = true;
                }
            }

            s.resolvedGameDir =  null;
            await Task.Run(() =>
            {
                s.resolvedGameDir = Host.Installations.InstallOptiScaler(
                    gameItem.Game,
                    s.optiCacheDir,
                    s.injectionMethodForGame,
                    s.installFakenvapiForGame,
                    s.fakeCacheDir,
                    s.installNukemFG,
                    s.nukemCacheDir,
                    optiscalerVersion: s.versionForGame,
                    profile: s.selectedProfile,
                    isRdna4: s.isRdna4ForFsr4, isRdna2: s.isRdna2ForFsr4,
                    installStreamline: s.installStreamlineForGame,
                    streamlineCachePath: s.streamlineCacheDir,
                    ensureFakenvapiIfMissing: s.isNightlyChannel,
                    installDlssEnabler: s.mfgWithEnabler,
                    dlssEnablerCachePath: s.dlssEnablerCacheDir,
                    installRenodx: s.installRenodxForGame,
                    renodxAddonCachePath: s.renodxAddonPath ?? "",
                    gpu: s.preferredGpuForFsr4,
                    dxgiSpoofing: s.selectedSpoofing
                );
            });

    }

    private async Task InstallGameComponentsAsync(BulkRunState s, BulkGameItem gameItem)
    {
            // ── FSR 4 Swap DLL injection ────────────────────────────────────────
            if (s.injectExtras && !string.IsNullOrEmpty(s.selectedExtrasVersion))
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (s.txtProgressStatus != null) s.txtProgressStatus.Text = $"Downloading FSR 4 Swap v{s.selectedExtrasVersion} for {gameItem.Name}...";
                    if (s.progressBar != null) s.progressBar.IsIndeterminate = false;
                });

                string extrasDllPath;
                var gameDirForSwap = s.resolvedGameDir ?? Host.Installations.DetermineInstallDirectory(gameItem.Game) ?? gameItem.Game.InstallPath;
                List<(string TargetPath, string SourceContentPath)> filesToInject = new();
                try
                {
                    var extrasProgress = new Progress<double>(p =>
                        Dispatcher.UIThread.Post(() => { if (s.progressBar != null) s.progressBar.Value = p; }));

                    extrasDllPath = await Host.Components.DownloadExtrasDllAsync(s.selectedExtrasVersion, extrasProgress);

                    // Multi-file packages (see ManageGameWindow's install path): every
                    // recognized file in the package is injected, or the fixed set configured
                    // in FSR 4 Swap Options (Settings) when the user chose "Choose default
                    // values". No per-game picker in a batch — same as RunBulkDllSwapAsync.
                    var packagedFiles = await Host.Components.GetExtrasPackagedFileNamesAsync(s.selectedExtrasVersion, extrasProgress);
                    if (packagedFiles.Count > 0)
                    {
                        var cacheDir = Host.Components.GetExtrasDllCachePath(s.selectedExtrasVersion);
                        var candidates = Fsr4Int8DllHelper.BuildSwapCandidates(GameInstallationService.ResolveExtrasRoot(gameDirForSwap), cacheDir, packagedFiles);
                        if (candidates.Count > 1 && !Host.Components.Config.Fsr4SwapAskEveryTime)
                            candidates = Fsr4Int8DllHelper.FilterCandidatesByDefaultKeys(candidates, Host.Components.Config.Fsr4SwapDefaultFileKeys);

                        if (candidates.Count == 0)
                        {
                            DebugWindow.Log($"[BulkInstall] No FSR 4 Swap files selected for {gameItem.Name} (check FSR 4 Swap Options), skipping the swap.");
                            goto SkipExtras;
                        }
                        filesToInject = candidates;
                    }
                    else
                    {
                        filesToInject.Add((System.IO.Path.Combine(gameDirForSwap, System.IO.Path.GetFileName(extrasDllPath)), extrasDllPath));
                    }
                }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[BulkInstall] Failed to download FSR 4 Swap v{s.selectedExtrasVersion}: {ex.Message}");
                    goto SkipExtras; // Skip FSR4 installation but continue with OptiPatcher
                }

                // Copy FSR 4 Swap DLL(s) to game directory
                await Task.Run(() =>
                {
                    foreach (var file in filesToInject)
                    {
                        Host.Installations.InjectExtrasDll(gameItem.Game, gameDirForSwap, file.TargetPath, file.SourceContentPath);
                        DebugWindow.Log($"[BulkInstall] Copied FSR 4 Swap DLL to {file.TargetPath} for {gameItem.Name}");
                    }
                    if (s.selectedExtrasNeedsInt8Fallback)
                    {
                        var customAmdxc64Path = Host.Components.GetCachedCustomAmdxc64Path(s.selectedExtrasVersion);
                        if (customAmdxc64Path != null)
                            Host.Installations.InstallCustomAmdxc64(gameDirForSwap, customAmdxc64Path);
                        // The fallback configuration only applies to INT8 packages.
                        Host.Installations.ConfigureFsr4IntFallback(gameDirForSwap, s.isRdna4ForFsr4, s.isRdna2ForFsr4);
                    }
                    gameItem.Game.Fsr4ExtraVersion = s.selectedExtrasVersion;
                });
            }
        SkipExtras:

            // ── OptiPatcher ────────────────────────────────────────────────────
            if (s.installOptiPatcher && !string.IsNullOrEmpty(s.selectedOptiPatcherVersion))
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (s.txtProgressStatus != null) s.txtProgressStatus.Text = $"Downloading OptiPatcher {s.selectedOptiPatcherVersion} for {gameItem.Name}...";
                    if (s.progressBar != null) s.progressBar.IsIndeterminate = true;
                });

                try
                {
                    var optiPatcherProgress = new Progress<double>(p =>
                        Dispatcher.UIThread.Post(() => { if (s.progressBar != null) { s.progressBar.IsIndeterminate = false; s.progressBar.Value = p; } }));

                    var optiPatcherAsiPath = await Host.Components.DownloadOptiPatcherAsync(s.selectedOptiPatcherVersion, optiPatcherProgress);

                    await Task.Run(() =>
                    {
                        var gameDir = s.resolvedGameDir ?? Host.Installations.DetermineInstallDirectory(gameItem.Game) ?? gameItem.Game.InstallPath;

                        Host.Installations.InstallAsiPlugin(gameDir, optiPatcherAsiPath);

                        // Re-run the spoofing override now that OptiPatcher.asi actually exists
                        // on disk — InstallOptiScaler's own ApplySpoofingSettings call ran before
                        // Host.Owner block copied the .asi, so its "Nukem needs Dxgi=true on OptiPatcher
                        // games" check always saw no OptiPatcher installed yet and left Dxgi=auto
                        // untouched.
                        Host.Installations.ApplySpoofingSettings(gameItem.Game, s.selectedSpoofing, gameDir);
                    });

                    Dispatcher.UIThread.Post(() => { if (s.progressBar != null) s.progressBar.IsIndeterminate = false; });
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() => { if (s.progressBar != null) s.progressBar.IsIndeterminate = false; });
                    DebugWindow.Log($"[BulkInstall][OptiPatcher] Failed for {gameItem.Name}: {ex.Message}");
                }
            }

            // ── XeFGUnlock (Intel Xe FG multiplier > x2) ────────────────────────
            if (s.installXeFGUnlock)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (s.txtProgressStatus != null) s.txtProgressStatus.Text = $"Downloading XeSS MFG unlock plugin for {gameItem.Name}...";
                    if (s.progressBar != null) s.progressBar.IsIndeterminate = true;
                });

                try
                {
                    // Empty resolves to latest inside DownloadXeFGUnlockAsync.
                    var xeFGUnlockVersion = Host.Components.LatestXeFGUnlockVersion ?? "";

                    var xeFGUnlockProgress = new Progress<double>(p =>
                        Dispatcher.UIThread.Post(() => { if (s.progressBar != null) { s.progressBar.IsIndeterminate = false; s.progressBar.Value = p; } }));

                    var xeFGUnlockAsiPath = await Host.Components.DownloadXeFGUnlockAsync(xeFGUnlockVersion, xeFGUnlockProgress);

                    await Task.Run(() =>
                    {
                        var gameDir = s.resolvedGameDir ?? Host.Installations.DetermineInstallDirectory(gameItem.Game) ?? gameItem.Game.InstallPath;
                        Host.Installations.InstallAsiPlugin(gameDir, xeFGUnlockAsiPath);
                    });

                    Dispatcher.UIThread.Post(() => { if (s.progressBar != null) s.progressBar.IsIndeterminate = false; });
                }
                catch (Exception ex)
                {
                    Dispatcher.UIThread.Post(() => { if (s.progressBar != null) s.progressBar.IsIndeterminate = false; });
                    DebugWindow.Log($"[BulkInstall][XeFGUnlock] Failed for {gameItem.Name}: {ex.Message}");
                }
            }

            s.verifyDir =  s.resolvedGameDir ?? Host.Installations.DetermineInstallDirectory(gameItem.Game) ?? gameItem.Game.InstallPath;
    }

    private async Task FinalizeGameInstallAsync(BulkRunState s, BulkGameItem gameItem)
    {
            s.verifyDir =  s.resolvedGameDir ?? Host.Installations.DetermineInstallDirectory(gameItem.Game) ?? gameItem.Game.InstallPath;

            // "Mod + OptiScaler": AMD-NR-bridge goes last, over every OptiScaler.ini layer above.
            if (s.bridgeForGame)
            {
                try
                {
                    if (_platform.IsWindows())
                        await new AmdNrBridgeService().EnsureAppliedAsync(gameItem.Game, s.verifyDir);
                    else
                        // Linux: no bridge — OptiScaler's ini values + Steam launch options.
                        await LinuxNrInstallHelper.FinishWithOptiScalerAsync(Host.Owner, gameItem.Game, s.verifyDir, s.injectionMethodForGame);
                }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[BulkInstall][SetupNr] AMD-NR-bridge could not be applied for {gameItem.Name}: {ex.Message}");
                    s.failedGames.Add($"• {gameItem.Name}: AMD-NR-bridge — {ex.Message}");
                }
            }

            // No per-game prompt in a batch: reapply once silently, report what still fails.
            s.iniMismatches =  await Task.Run(() =>
            {
                var mismatches = Host.Installations.VerifyIniSettings(s.verifyDir);
                return mismatches.Count == 0 ? mismatches : Host.Installations.ReapplyIniSettings(s.verifyDir);
            });
            if (s.iniMismatches.Count > 0) s.iniFailedGames.Add(gameItem.Name);

            gameItem.IsInstalled = true;
            gameItem.CanInstall = false;
            gameItem.IsSelected = false;
        }
    private async Task FinishAsync(BulkRunState s)
    {
        await new ConfirmDialog(
            Host.Owner,
            "Bulk Installation Complete",
            $"Successfully installed OptiScaler on {s.completedCount} game{(s.completedCount != 1 ? "s" : "")}." +
            (s.iniFailedGames.Count == 0 ? "" : "\n\n" + string.Format(Host.String("TxtIniVerifyBulkSummary",
                "OptiScaler.ini could not be fully configured for: {0}. Open Manage for these games and reinstall."), string.Join(", ", s.iniFailedGames))) +
            (s.failedGames.Count == 0 ? "" : "\n\n" + string.Format(Host.String("TxtBulkInstallFailedGames",
                "Installation failed for {0} game(s):\n\n{1}"), s.failedGames.Count, string.Join("\n", s.failedGames))),
            isAlert: true
        ).ShowDialog<bool>(Host.Owner);

        Host.Close();
    }

    private sealed class BulkRunState
    {
        public List<BulkGameItem> selectedGames { get; set; } = default!;
        public Button? btnInstallScan { get; set; } 
        public Button? btnCancelScan { get; set; } 
        public List<BulkGameItem> antiCheatGames { get; set; } = default!;
        public ComboBox? cmbOptiVersion { get; set; } 
        public ComboBox? cmbInjectionMethod { get; set; } 
        public ComboBox? cmbExtrasVersion { get; set; } 
        public ComboBox? cmbOptiPatcher { get; set; } 
        public ComboBox? cmbFakenvapiVersion { get; set; } 
        public ComboBox? cmbNukemFGVersion { get; set; } 
        public ComboBox? cmbProfile { get; set; } 
        public string? setupNrMode { get; set; } 
        public string? selectedDanielVersion { get; set; } 
        public string version { get; set; } = default!;
        public ComboBoxItem? selectedFakenvapiItem { get; set; } 
        public string? selectedFakenvapiVersion { get; set; } 
        public bool installFakenvapi { get; set; } = default!;
        public ComboBoxItem? selectedNukemFGItem { get; set; } 
        public string? selectedNukemFGVersion { get; set; } 
        public bool installNukemFG { get; set; } = default!;
        public ComboBoxItem? injectionItem { get; set; } 
        public string injectionMethod { get; set; } = default!;
        public ComboBoxItem? selectedExtrasItem { get; set; } 
        public string? selectedExtrasVersion { get; set; } 
        public bool injectExtras { get; set; } = default!;
        public bool selectedExtrasNeedsInt8Fallback { get; set; } = default!;
        public ComboBoxItem? selectedOptiPatcherItem { get; set; } 
        public string? selectedOptiPatcherVersion { get; set; } 
        public bool installOptiPatcher { get; set; } = default!;
        public OptiScalerProfile? selectedProfile { get; set; } 
        public ComboBox? cmbSpoofing { get; set; } 
        public string selectedSpoofing { get; set; } = default!;
        public ComboBox? cmbRenodx { get; set; } 
        public bool renodxRequested { get; set; } = default!;
        public RenodxModsService? renodxModsService { get; set; } 
        public Button? btnInstall { get; set; } 
        public Button? btnCancel { get; set; } 
        public Border? progressSection { get; set; } 
        public TextBlock? txtProgressStatus { get; set; } 
        public TextBlock? txtProgressCount { get; set; } 
        public ProgressBar? progressBar { get; set; } 
        public int totalGames { get; set; } = default!;
        public int currentGame { get; set; } = default!;
        public DlssNrOnAmdService dlssNrService { get; set; } = default!;
        public bool nvngxDeclinedThisBatch { get; set; } = default!;
        public GpuInfo? preferredGpuForFsr4 { get; set; } 
        public bool isRdna4ForFsr4 { get; set; } = default!;
        public bool isRdna2ForFsr4 { get; set; } = default!;
        public bool isNightlyChannel { get; set; } = default!;
        public FrameGenerationConfigurationService fgConfigService { get; set; } = default!;
        public bool installStreamline { get; set; } = default!;
        public bool mfgWithEnabler { get; set; } = default!;
        public bool installXeFGUnlock { get; set; } = default!;
        public string streamlineCacheDir { get; set; } = default!;
        public string dlssEnablerCacheDir { get; set; } = default!;
        public string? nightlyFakenvapiCacheDir { get; set; } 
        public List<string> iniFailedGames { get; set; } = default!;
        public List<string> failedGames { get; set; } = default!;
        public int completedCount { get; set; } = default!;
        public string versionForGame { get; set; } = default!;
        public string injectionMethodForGame { get; set; } = default!;
        public bool bridgeForGame { get; set; } = default!;
        public IProgress<double>? downloadProgress { get; set; } 
        public string optiCacheDir { get; set; } = default!;
        public bool installFakenvapiForGame { get; set; } = default!;
        public string fakeCacheDir { get; set; } = default!;
        public string nukemCacheDir { get; set; } = default!;
        public bool installStreamlineForGame { get; set; } = default!;
        public string? renodxAddonPath { get; set; } 
        public bool installRenodxForGame { get; set; } = default!;
        public string? resolvedGameDir { get; set; } 
        public string verifyDir { get; set; } = default!;
        public List<string> iniMismatches { get; set; } = default!;
        public DlssNrOnAmdService.QuickPathResult dlssNrResult { get; set; } = default!;
        public bool fakenvapiMissing { get; set; } = default!;
    }
}
