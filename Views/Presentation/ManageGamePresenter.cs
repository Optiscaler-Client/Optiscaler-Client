using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Views;

namespace OptiscalerClient.Views.Presentation;

/// <summary>
/// State and commands for the Manage Game install flow. The window supplies dialogs, controls and
/// game state through <see cref="IManageGameHost"/>; install decisions and sequencing live here.
/// </summary>
public sealed class ManageGamePresenter
{
    private readonly IManageGameHost Host;
    private readonly IPlatformCapabilities _platform;
    private readonly IViewServices _viewServices;

    public ManageGamePresenter(
        IManageGameHost host,
        IPlatformCapabilities? platform = null,
        IViewServices? viewServices = null)
    {
        Host = host ?? throw new ArgumentNullException(nameof(host));
        _platform = platform ?? PlatformServiceFactory.CreatePlatformCapabilities();
        _viewServices = viewServices ?? AppViewServices.Default;
    }

    internal IViewServices ViewServices => _viewServices;

    /// <summary>The capability instance driving this presenter's platform branches.</summary>
    public IPlatformCapabilities Platform => _platform;

    public bool IsRunning { get; private set; }

    public async Task RunAsync(bool isManualMode)
    {
        if (IsRunning) return;
        IsRunning = true;
        try
        {
            if (!await Host.ConfirmAntiCheatRiskAsync()) return;

            // Mode B ("daniel-and-opti") commits the daniel-mod files (and Game state) as soon as
            // that step succeeds, well before the OptiScaler half below even starts — cancelling or
            // failing anywhere after that (the manual-install folder picker, a corrupt-artifact
            // prompt, a wrapper-download error, InstallOptiScaler itself throwing) used to leave that
            // half-done state sitting in the game folder with nothing to clean it up. These three
            // track whether Host.Owner call needs to undo that half if the OptiScaler half never finishes —
            // see RollbackFreshDanielModAsync and its call sites below.
            bool danielFreshThisRun = false;
            string? danielFreshGameDir = null;
            bool moddedInstallSucceeded = false;
            // Set only on Linux, to the exact folder guentra's fork actually installed into (auto-
            // detected or manually picked) — reused below for the OptiScaler half of Mode B instead of
            // resolving it a second time, which used to mean a second, independent file picker under
            // Manual Install that could point at a different folder than the one the mod just used.
            string? linuxModeBGameDir = null;


            // A saved "Setup NR" run is pending for Host.Owner game (see CmbSetupNr_SelectionChanged) — the
            // interactive part (staging + running danielblnc's console installer) happens here,
            // triggered by Host.Owner same Install button rather than a separate one in that dialog.
            // Mode A (danielblnc only) stops here; Mode B falls through to the normal install below,
            // which targets the wrapper Custom version already auto-selected when Setup NR was saved.
            // Linux has no mode selector: the mod goes in on its own when OptiScaler is set to
            // "None", and together with the selected OptiScaler version otherwise.
            if (!_platform.IsWindows() && !string.IsNullOrEmpty(Host.Game.PendingDlssNrOnAmdMode))
                Host.Game.PendingDlssNrOnAmdMode = Host.IsOptiScalerNoneSelected() ? "daniel-only" : AmdNrBridgeService.BridgeMode;

            if (!string.IsNullOrEmpty(Host.Game.PendingDlssNrOnAmdMode))
            {
                var pendingOutcome = await RunPendingModStageAsync(isManualMode);
                if (!pendingOutcome.Continue) return;
                danielFreshThisRun = pendingOutcome.DanielFreshThisRun;
                danielFreshGameDir = pendingOutcome.DanielFreshGameDir;
                linuxModeBGameDir = pendingOutcome.LinuxModeBGameDir;
            }
            else if (Host.Game.InstalledDlssNrOnAmdMode == AmdNrBridgeService.BridgeMode && _platform.IsWindows())
            {
                // Reinstall/update of an existing "Mod + OptiScaler" game — also how a legacy install
                // made with the discontinued MatheusGViana wrapper migrates: the new OptiScaler build
                // gets AMD-NR-bridge on top, at the version picked in CmbAmdNrBridgeVersion.
                if (!await Host.PrepareAmdNrBridgeVersionAsync()) return;
            }

            var btnInstall = Host.FindControl<Button>("BtnInstall");
            var btnInstallManual = Host.FindControl<Button>("BtnInstallManual");
            var btnUninstall = Host.FindControl<Button>("BtnUninstall");
            var cmbOptiVersion = Host.FindControl<ComboBox>("CmbOptiVersion");
            var cmbExtrasVersion = Host.FindControl<ComboBox>("CmbExtrasVersion");
            var bdProgress = Host.FindControl<Border>("BdProgress");
            var prgDownload = Host.FindControl<ProgressBar>("PrgDownload");
            var txtProgressState = Host.FindControl<TextBlock>("TxtProgressState");
            var cmbInjectionMethod = Host.FindControl<ComboBox>("CmbInjectionMethod");

            // Read selected Fakenvapi version before any async work
            var cmbFakenvapiVersion = Host.FindControl<ComboBox>("CmbFakenvapiVersion");
            var selectedFakenvapiItem = cmbFakenvapiVersion?.SelectedItem as ComboBoxItem;
            var selectedFakenvapiVersion = selectedFakenvapiItem?.Tag?.ToString();
            bool installFakenvapi = !string.IsNullOrEmpty(selectedFakenvapiVersion) &&
                                    !selectedFakenvapiVersion.Equals("none", StringComparison.OrdinalIgnoreCase) &&
                                    selectedFakenvapiVersion != "__manage__";

            // Read selected NukemFG version before any async work
            var cmbNukemFGVersion = Host.FindControl<ComboBox>("CmbNukemFGVersion");
            var selectedNukemFGItem = cmbNukemFGVersion?.SelectedItem as ComboBoxItem;
            var selectedNukemFGVersion = selectedNukemFGItem?.Tag?.ToString();
            bool installNukemFG = !string.IsNullOrEmpty(selectedNukemFGVersion) &&
                                  !selectedNukemFGVersion.Equals("none", StringComparison.OrdinalIgnoreCase) &&
                                  selectedNukemFGVersion != "__manage__";

            // Read selected Extras (FSR 4 Swap) version before any async work
            var extrasComponentService = Host.Components;
            var selectedExtrasItem = cmbExtrasVersion?.SelectedItem as ComboBoxItem;
            var selectedExtrasVersion = selectedExtrasItem?.Tag?.ToString();
            bool injectExtras = !string.IsNullOrEmpty(selectedExtrasVersion) &&
                                !selectedExtrasVersion.Equals("none", StringComparison.OrdinalIgnoreCase);
            bool selectedExtrasNeedsInt8Fallback = injectExtras && extrasComponentService.UsesLegacyFsr4Int8Fallback(selectedExtrasVersion!);

            // Read selected OptiPatcher version before any async work
            var cmbOptiPatcherVersion = Host.FindControl<ComboBox>("CmbOptiPatcherVersion");
            var selectedOptiPatcherItem = cmbOptiPatcherVersion?.SelectedItem as ComboBoxItem;
            var selectedOptiPatcherVersion = selectedOptiPatcherItem?.Tag?.ToString();
            bool installOptiPatcher = !string.IsNullOrEmpty(selectedOptiPatcherVersion) &&
                                      !selectedOptiPatcherVersion.Equals("none", StringComparison.OrdinalIgnoreCase);

            // Read selected DXGI Spoofing option before any async work
            var cmbSpoofing = Host.FindControl<ComboBox>("CmbSpoofing");
            var selectedSpoofing = (cmbSpoofing?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "auto";

            // Read selected RenoDX option before any async work (experimental, opt-in). The actual
            // resolution (Auto lookup/download, ReShade-presence check, failure modals) needs
            // network + dialogs, so it happens later in Host.Owner method, right before the Task.Run —
            // same shape as the Fakenvapi-nightly/DLSS-Enabler-Mirror pre-install resolution below.
            // Tag is "none" (default — never tries to fetch anything), "auto", a full cached file
            // path, or "__manage__" (never actually installed, the combo snaps back to "none" on
            // selection).
            var cmbRenodxVersion = Host.FindControl<ComboBox>("CmbRenodxVersion");
            var selectedRenodxTag = (cmbRenodxVersion?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            bool renodxRequested = extrasComponentService.Config.ShowExperimentalFeatures &&
                                    !string.IsNullOrEmpty(selectedRenodxTag) &&
                                    selectedRenodxTag != "none" &&
                                    selectedRenodxTag != "__manage__";

            // ── DLL-swap mode: OptiScaler version is "None" ─────────────────────────────
            // Ignores the normal install flow entirely (profile, injection method, Fakenvapi,
            // NukemFG, OptiPatcher — none of that applies to a bare DLL swap). See plan §3/§5.D.
            var earlyOptiTag = (cmbOptiVersion?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
            if (string.Equals(earlyOptiTag, "none", StringComparison.OrdinalIgnoreCase))
            {
                // HelixSR selected: install it through the same bottom buttons (auto/manual)
                // instead of the dedicated button.
                var helixEarly = (Host.FindControl<ComboBox>("CmbHelixSRVersion")?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                if (!string.IsNullOrEmpty(helixEarly) && !helixEarly.Equals("none", StringComparison.OrdinalIgnoreCase))
                {
                    if (!await Host.ConfirmAntiCheatRiskAsync()) return;
                    await Host.ExecuteHelixSRInstallAsync(isManualMode);
                    return;
                }

                bool installDlssgSm86 = Host.HasDlssgSm86PendingInstall();
                if (!injectExtras && !installDlssgSm86)
                {
                    // Defense #2 — buttons should already be disabled for Host.Owner combination
                    // (UpdateInstallButtonsForSwapState), Host.Owner is the last-resort guard.
                    await new ConfirmDialog(Host.Owner,
                        Host.String("TxtErrNoOptiOrExtrasTitle", "Nothing to install"),
                        Host.String("TxtErrNoOptiOrExtrasText", "Select an OptiScaler version or an FSR 4 Swap version before installing.")
                    ).ShowDialog<object>(Host.Owner);
                    return;
                }

                if (injectExtras)
                    await Host.ExecuteDllSwapAsync(isManualMode, selectedExtrasVersion!);
                if (installDlssgSm86)
                    await Host.RunDlssgSm86StandaloneInstallAsync(isManualMode);
                return;
            }

            try
            {
                var componentService = Host.Components;
                var installService = Host.Installations;

                var selectedVersionItem = cmbOptiVersion?.SelectedItem as ComboBoxItem;
                var optiscalerVersion = selectedVersionItem?.Tag?.ToString();

                if (string.IsNullOrEmpty(optiscalerVersion))
                {
                    await new ConfirmDialog(Host.Owner, "Error", "No OptiScaler version selected.").ShowDialog<object>(Host.Owner);
                    return;
                }

                if (ComponentManagementService.IsOptiScalerDownloadActive(optiscalerVersion))
                {
                    var inProgressFmt = Host.String("TxtDownloadInProgressFormat", "A download is already in progress for v{0}.");
                    await Host.ShowToastAsync(string.Format(inProgressFmt, optiscalerVersion));
                    return;
                }

                // On Linux, Mode B already resolved (and installed guentra's fork into) a folder above
                // — reuse it here instead of asking again under Manual Install, which used to open a
                // second, independent file picker for OptiScaler right after the mod's own and could
                // end up pointed at a different folder, splitting the install across both.
                string? overrideGameDir = linuxModeBGameDir;
                if (overrideGameDir == null && isManualMode)
                {
                    var files = await Host.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions()
                    {
                        Title = "Select Game Executable (Main .exe)",
                        AllowMultiple = false,
                        FileTypeFilter = new[]
                        {
                            new FilePickerFileType("Executable Files (*.exe)")
                            {
                                Patterns = new[] { "*.exe" }
                            },
                            new FilePickerFileType("All files")
                            {
                                Patterns = new[] { "*.*" }
                            }
                        }
                    });

                    if (files == null || !files.Any()) return; // User cancelled
                    overrideGameDir = System.IO.Path.GetDirectoryName(files[0].Path.LocalPath);
                }

                // ── Pre-install corrupt artifact check (fresh installs only) ───────────────
                // For updates the manifest already tracks everything; only fresh installs need
                // Host.Owner check because there is no manifest to tell us the state is clean.
                if (!Host.Game.IsOptiscalerInstalled)
                {
                    var checkService = Host.Installations;
                    var checkDir = overrideGameDir ?? checkService.DetermineInstallDirectory(Host.Game);
                    if (!string.IsNullOrEmpty(checkDir) && Directory.Exists(checkDir)
                        && GameInstallationService.HasCorruptArtifacts(checkDir))
                    {
                        var choice = await Host.ShowCorruptInstallWarningAsync();
                        if (choice == "cancel")
                            return;

                        if (choice == "clean")
                        {
                            try
                            {
                                var filesToClean = Host.PreInstallCleanupSelectedFiles;
                                Host.PreInstallCleanupSelectedFiles = null;
                                await Task.Run(() => checkService.ForceFolderCleanup(Host.Game, filesToClean));
                                Host.NeedsScan = true;
                                Host.UpdateStatus();
                            }
                            catch (Exception cleanEx)
                            {
                                Host.PreInstallCleanupSelectedFiles = null;
                                var errTitle = Host.String("TxtError", "Error");
                                await new ConfirmDialog(Host.Owner, errTitle,
                                    $"Cleanup before install failed:\n{cleanEx.Message}").ShowDialog<object>(Host.Owner);
                                return;
                            }
                        }
                        // "continue" → fall through to normal install
                    }
                }

                // DLSS FG for RTX 20/30 set to "None" while installed: removed before OptiScaler goes in.
                if (!await Host.RemoveDeselectedDlssgSm86Async()) return;

                if (btnInstall != null) btnInstall.IsEnabled = false;
                if (btnInstallManual != null) btnInstallManual.IsEnabled = false;
                if (btnUninstall != null) btnUninstall.IsEnabled = false;
                if (cmbOptiVersion != null) cmbOptiVersion.IsEnabled = false;

                bool retryDone = false;
            RetryFullInstall:

                bool isDownloadingOpti = true;
                var progress = new Progress<double>(p =>
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (!isDownloadingOpti) return;

                        if (bdProgress != null && bdProgress.IsVisible != true)
                            bdProgress.IsVisible = true;

                        if (p < 0) // sentinel: extraction phase started, no byte-level progress available
                        {
                            if (prgDownload != null) prgDownload.IsIndeterminate = true;
                            var extractFormat = Host.String("TxtExtractingFormat", "Extracting and installing v{0}...");
                            if (txtProgressState != null) txtProgressState.Text = string.Format(extractFormat, optiscalerVersion);
                            return;
                        }

                        if (prgDownload != null)
                        {
                            prgDownload.IsIndeterminate = false;
                            prgDownload.Value = p;
                        }
                        var formatInstalling = Host.String("TxtInstallingFormat", "Downloading OptiScaler v{0}... {1}%");
                        if (txtProgressState != null) txtProgressState.Text = string.Format(formatInstalling, optiscalerVersion, (int)p);
                    });
                });

                string optiCacheDir;
                try
                {
                    optiCacheDir = await componentService.DownloadOptiScalerAsync(optiscalerVersion, progress);
                    isDownloadingOpti = false;

                    // Hide after download finishes
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (prgDownload != null) prgDownload.IsIndeterminate = false;
                        if (bdProgress != null) bdProgress.IsVisible = false;
                    });
                }
                catch (VersionUnavailableException vex)
                {
                    isDownloadingOpti = false;
                    Dispatcher.UIThread.Post(() => { if (prgDownload != null) prgDownload.IsIndeterminate = false; if (bdProgress != null) bdProgress.IsVisible = false; });
                    if (vex.Message.Contains("Download already in progress", StringComparison.OrdinalIgnoreCase))
                    {
                        var inProgressFmt2 = Host.String("TxtDownloadInProgressFormat", "A download is already in progress for v{0}.");
                        await Host.ShowToastAsync(string.Format(inProgressFmt2, vex.Version));
                    }
                    else
                    {
                        var title = Host.String("TxtError", "Error");
                        var msg = Host.String(
                            "TxtVersionUnavailable",
                            "Cannot install OptiScaler v{0} right now.\n\nCheck your internet connection and try again later.");
                        await new ConfirmDialog(Host.Owner, title, string.Format(msg, vex.Version)).ShowDialog<object>(Host.Owner);
                    }
                    return;
                }
                catch (Exception ex)
                {
                    isDownloadingOpti = false;
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (prgDownload != null) prgDownload.IsIndeterminate = false;
                        if (bdProgress != null) bdProgress.IsVisible = false;
                    });
                    var msgFormat = Host.String("TxtDownloadErrorPrefix", "Failed to download OptiScaler: {0}");
                    var title = Host.String("TxtError", "Error");
                    await new ConfirmDialog(Host.Owner, title, string.Format(msgFormat, ex.Message)).ShowDialog<Object>(Host.Owner);
                    return;
                }
                finally
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (btnInstall != null) btnInstall.IsEnabled = true;
                        if (btnInstallManual != null) btnInstallManual.IsEnabled = true;
                        if (btnUninstall != null) btnUninstall.IsEnabled = true;
                        if (cmbOptiVersion != null) cmbOptiVersion.IsEnabled = true;
                    });
                }

                // Streamline is no longer tied to "is Host.Owner a Nightly version" — it's tied to
                // whether the game's (Auto-resolved) FG configuration actually needs it: either
                // FGInput=dlssg or FGOutput=dlssg (with or without DLSS Enabler as the NVNGX
                // replacement). isNightlyChannel is kept separately below only for the
                // Fakenvapi-bundling quirk of Nightly packages.
                var fgConfigService = Host.FrameGeneration;
                var installGpu = GpuSelectionHelper.GetPreferredGpu(Host.Gpu, componentService.Config.DefaultGpuId);
                var isNightlyChannel = componentService.IsNightlyOptiScalerVersion(optiscalerVersion);
                var installStreamline = Host.Game.FrameGenerationSettings != null &&
                    fgConfigService.RequiresStreamline(Host.Game.FrameGenerationSettings, fgConfigService.DetectCapabilities(Host.Game, installGpu), optiscalerVersion);
                var mfgWithEnabler = Host.Game.FrameGenerationSettings?.Route != FrameGenerationRoute.Disabled &&
                    Host.Game.FrameGenerationSettings?.Output == FrameGenerationOutput.DlssG &&
                    Host.Game.FrameGenerationSettings?.NvngxReplacement is FrameGenerationNvngxReplacement.Arturs or FrameGenerationNvngxReplacement.Combo;
                // XeFGUnlock.asi is installed whenever XeFg output is selected, regardless of multiplier.
                var installXeFGUnlock = Host.Game.FrameGenerationSettings?.Output == FrameGenerationOutput.XeFg;
                var streamlineCacheDir = string.Empty;
                if (installStreamline)
                {
                    try
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (btnInstall != null) btnInstall.IsEnabled = false;
                            if (btnInstallManual != null) btnInstallManual.IsEnabled = false;
                            if (btnUninstall != null) btnUninstall.IsEnabled = false;
                            if (cmbOptiVersion != null) cmbOptiVersion.IsEnabled = false;
                            if (bdProgress != null) bdProgress.IsVisible = true;
                            if (prgDownload != null) prgDownload.IsIndeterminate = true;
                            if (txtProgressState != null)
                            {
                                var extractFormat = Host.String("TxtExtractingFormat", "Extracting and installing v{0}...");
                                txtProgressState.Text = string.Format(extractFormat, "Streamline");
                            }
                        });
                        var streamlineVersion = Host.Game.FrameGenerationSettings?.StreamlineVersion;
                        if (string.IsNullOrEmpty(streamlineVersion))
                            streamlineVersion = componentService.LatestStreamlineVersion;
                        streamlineCacheDir = await componentService.DownloadStreamlineAsync(streamlineVersion ?? "");
                    }
                    catch (Exception ex)
                    {
                        var title = Host.String("TxtError", "Error");
                        await new ConfirmDialog(Host.Owner, title, ex.Message).ShowDialog<object>(Host.Owner);
                        return;
                    }
                    finally
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (prgDownload != null) prgDownload.IsIndeterminate = false;
                            if (bdProgress != null) bdProgress.IsVisible = false;
                            if (btnInstall != null) btnInstall.IsEnabled = true;
                            if (btnInstallManual != null) btnInstallManual.IsEnabled = true;
                            if (btnUninstall != null) btnUninstall.IsEnabled = true;
                            if (cmbOptiVersion != null) cmbOptiVersion.IsEnabled = true;
                        });
                    }
                }

                var fakeCacheDir = installFakenvapi
                    ? componentService.GetFakenvapiCachePath(selectedFakenvapiVersion!)
                    : componentService.GetFakenvapiCachePath();
                var nukemCacheDir = installNukemFG
                    ? componentService.GetNukemFGCachePath(selectedNukemFGVersion!)
                    : componentService.GetNukemFGCachePath();

                var selectedItem = cmbInjectionMethod?.SelectedItem as ComboBoxItem;
                var injectionMethod = selectedItem?.Tag?.ToString() ?? "dxgi.dll";


                // "Mod + OptiScaler": danielblnc's mod is always installed as dbghelp.dll (see
                // DlssNrOnAmdService.DriveInstallerAsync) — OptiScaler can't take that same name.
                if (Host.Game.InstalledDlssNrOnAmdMode == AmdNrBridgeService.BridgeMode &&
                    injectionMethod.Equals("dbghelp.dll", StringComparison.OrdinalIgnoreCase))
                {
                    DebugWindow.Log("[SetupNr] dbghelp.dll is used by danielblnc's mod — installing OptiScaler as dxgi.dll instead.");
                    injectionMethod = "dxgi.dll";
                }
                // On Linux the fork itself takes version.dll, d3d12.dll and d3d12core.dll.
                if (!_platform.IsWindows() && Host.Game.IsDlssNrOnAmdInstalled &&
                    new[] { "version.dll", "d3d12.dll", "d3d12core.dll", "amdhip64_7.dll" }.Contains(injectionMethod, StringComparer.OrdinalIgnoreCase))
                {
                    DebugWindow.Log($"[SetupNr] {injectionMethod} is used by the Linux NR fork — installing OptiScaler as dxgi.dll instead.");
                    injectionMethod = "dxgi.dll";
                }

                // Nightly packages do not bundle Fakenvapi. Do not overwrite an existing game
                // copy; otherwise resolve the current release and include it in Host.Owner install.
                var nightlyGameDir = overrideGameDir ?? installService.DetermineInstallDirectory(Host.Game);
                if (isNightlyChannel && (string.IsNullOrWhiteSpace(nightlyGameDir) ||
                    !File.Exists(System.IO.Path.Combine(nightlyGameDir, "fakenvapi.dll"))))
                {
                    try
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (bdProgress != null) bdProgress.IsVisible = true;
                            if (prgDownload != null) prgDownload.IsIndeterminate = true;
                        });
                        fakeCacheDir = await componentService.DownloadLatestFakenvapiAsync();
                        installFakenvapi = true;
                    }
                    catch (Exception ex)
                    {
                        var title = Host.String("TxtError", "Error");
                        await new ConfirmDialog(Host.Owner, title, ex.Message).ShowDialog<object>(Host.Owner);
                        return;
                    }
                    finally
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (prgDownload != null) prgDownload.IsIndeterminate = false;
                            if (bdProgress != null) bdProgress.IsVisible = false;
                        });
                    }
                }

                // Download Fakenvapi if not cached yet
                if (!isNightlyChannel && installFakenvapi && !componentService.IsFakenvapiCached(selectedFakenvapiVersion!))
                {
                    try
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (btnInstall != null) btnInstall.IsEnabled = false;
                            if (btnInstallManual != null) btnInstallManual.IsEnabled = false;
                            if (btnUninstall != null) btnUninstall.IsEnabled = false;
                            if (cmbOptiVersion != null) cmbOptiVersion.IsEnabled = false;
                            if (bdProgress != null) bdProgress.IsVisible = true;
                            if (txtProgressState != null) txtProgressState.Text = $"Downloading Fakenvapi v{selectedFakenvapiVersion}...";
                            if (prgDownload != null) prgDownload.IsIndeterminate = false;
                        });

                        var fakeProgress = new Progress<double>(p =>
                            Dispatcher.UIThread.Post(() => { if (prgDownload != null) prgDownload.Value = p; }));

                        fakeCacheDir = await componentService.DownloadFakenvapiAsync(selectedFakenvapiVersion!, fakeProgress);
                    }
                    catch (Exception ex)
                    {
                        await new ConfirmDialog(Host.Owner, "Error", $"Failed to download Fakenvapi: {ex.Message}").ShowDialog<object>(Host.Owner);
                        return;
                    }
                    finally
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (prgDownload != null) prgDownload.IsIndeterminate = false;
                            if (bdProgress != null) bdProgress.IsVisible = false;
                            if (btnInstall != null) btnInstall.IsEnabled = true;
                            if (btnInstallManual != null) btnInstallManual.IsEnabled = true;
                            if (btnUninstall != null) btnUninstall.IsEnabled = true;
                            if (cmbOptiVersion != null) cmbOptiVersion.IsEnabled = true;
                        });
                    }
                }

                if (installNukemFG && (!Directory.Exists(nukemCacheDir) || !File.Exists(System.IO.Path.Combine(nukemCacheDir, "dlssg_to_fsr3_amd_is_better.dll"))))
                {
                    await new ConfirmDialog(Host.Owner, "Error", $"NukemFG version '{selectedNukemFGVersion}' is not available in cache.\nPlease import it first via Manage versions.").ShowDialog<object>(Host.Owner);
                    return;
                }

                // RenoDX (experimental, opt-in): resolve the actual addon file now — Auto tries the
                // per-game cache first, then a wiki lookup + direct download; a specific cached path
                // (the combo's non-"auto" tag IS the full file path, see PopulateRenodxComboBox)
                // just uses that directly, no network. Two failure paths need a modal right here —
                // InstallOptiScaler has no UI to show one: nothing could be resolved at all, or
                // ReShade wasn't detected in the game folder (RenoDX requires it).
                string? renodxAddonPath = null;
                bool installRenodx = false;
                if (renodxRequested)
                {
                    var renodxGameKey = Host.ResolveRenodxGameKey();
                    if (selectedRenodxTag == "auto")
                    {
                        renodxAddonPath = componentService.GetCachedRenodxAddonPath(renodxGameKey);
                        if (string.IsNullOrEmpty(renodxAddonPath))
                        {
                            var renodxModsService = _viewServices.RenodxMods;
                            if (renodxModsService.TryGetForGame(Host.Game.Name, out var renodxEntry) &&
                                !string.IsNullOrEmpty(renodxEntry?.SnapshotUrl))
                            {
                                try
                                {
                                    Dispatcher.UIThread.Post(() =>
                                    {
                                        if (bdProgress != null) bdProgress.IsVisible = true;
                                        if (prgDownload != null) prgDownload.IsIndeterminate = true;
                                        if (txtProgressState != null) txtProgressState.Text = "Downloading RenoDX addon...";
                                    });
                                    renodxAddonPath = await componentService.DownloadRenodxAddonAsync(
                                        renodxEntry!.SnapshotUrl!, renodxGameKey, renodxEntry.GameName);
                                }
                                catch (Exception ex)
                                {
                                    DebugWindow.Log($"[Install] RenoDX auto-download failed: {ex.Message}");
                                    renodxAddonPath = null;
                                }
                                finally
                                {
                                    Dispatcher.UIThread.Post(() =>
                                    {
                                        if (prgDownload != null) prgDownload.IsIndeterminate = false;
                                        if (bdProgress != null) bdProgress.IsVisible = false;
                                    });
                                }
                            }
                        }
                    }
                    else
                    {
                        renodxAddonPath = selectedRenodxTag;
                    }

                    if (string.IsNullOrEmpty(renodxAddonPath))
                    {
                        // Doesn't proceed with the install at all — same precedent as the NukemFG
                        // cache-miss check just above (return instead of silently dropping the
                        // component and continuing), since the user explicitly asked for RenoDX
                        // (selected something other than "None") and it couldn't be honored.
                        await new ConfirmDialog(Host.Owner,
                            Host.String("TxtRenodxNotFoundTitle", "Couldn't get the RenoDX addon automatically"),
                            Host.String("TxtRenodxNotFoundMsg", "Download it manually from the RenoDX Mods wiki and add it from Manage Local Versions if you'd like to use it."),
                            isAlert: true,
                            linkUrl: RenodxModsService.WikiUrl,
                            linkText: Host.String("TxtRenodxWikiLinkText", "Open the RenoDX Mods wiki")
                        ).ShowDialog<object>(Host.Owner);
                        return;
                    }
                    else
                    {
                        var renodxGameDir = overrideGameDir ?? installService.DetermineInstallDirectory(Host.Game);
                        var reshadeDetected = Host.IsReshadeInstalledForGame(renodxGameDir);

                        if (reshadeDetected)
                        {
                            installRenodx = true;
                        }
                        else
                        {
                            var proceedAnyway = await new ConfirmDialog(Host.Owner,
                                Host.String("TxtRenodxReshadeMissingTitle", "ReShade not detected"),
                                Host.String("TxtRenodxReshadeMissingMsg", "RenoDX requires ReShade to already be installed in Host.Owner game's folder, and it wasn't detected. Install it first from reshade.me, or continue anyway if you already have it under a different setup."),
                                confirmText: Host.String("TxtBtnProceedAnyway", "Proceed anyway"),
                                linkUrl: "https://reshade.me",
                                linkText: Host.String("TxtRenodxOpenReshadeLinkText", "Open reshade.me")
                            ).ShowDialog<bool>(Host.Owner);

                            // Cancel aborts the whole install, same as the "not found" case above —
                            // it doesn't silently fall back to installing everything except RenoDX.
                            if (!proceedAnyway) return;
                            installRenodx = true;
                        }
                    }
                }

                // Show extraction status
                Dispatcher.UIThread.Post(() =>
                {
                    if (bdProgress != null) bdProgress.IsVisible = true;
                    if (txtProgressState != null)
                    {
                        var extractFormat = Host.String("TxtExtractingFormat", "Extracting and installing v{0}...");
                        txtProgressState.Text = string.Format(extractFormat, optiscalerVersion);
                    }
                    if (prgDownload != null) prgDownload.IsIndeterminate = true;
                });

                // Get selected profile
                OptiScalerProfile? selectedProfile = null;
                var cmbProfile = Host.FindControl<ComboBox>("CmbProfile");
                if (cmbProfile?.SelectedItem is ComboBoxItem profileItem && profileItem.Tag is OptiScalerProfile profile)
                {
                    selectedProfile = profile;
                }

                var preferredGpuForFsr4 = GpuSelectionHelper.GetPreferredGpu(Host.Gpu, componentService.Config.DefaultGpuId);
                var isRdna4 = GpuSelectionHelper.IsRdna4(preferredGpuForFsr4);
                var isRdna2 = GpuSelectionHelper.IsRdna2(preferredGpuForFsr4);

                var dlssEnablerCacheDir = string.Empty;
                if (mfgWithEnabler)
                {
                    var enablerVersion = Host.Game.FrameGenerationSettings!.DlssEnablerVersion;
                    if (string.IsNullOrEmpty(enablerVersion))
                    {
                        var title = Host.String("TxtError", "Error");
                        await new ConfirmDialog(Host.Owner, title,
                            Host.String("TxtNoDlssEnablerVersionSelected", "No DLSS Enabler version selected. Configure Frame Generation for Host.Owner game first.")
                        ).ShowDialog<object>(Host.Owner);
                        return;
                    }

                    if (ComponentManagementService.IsDlssEnablerMirrorTag(enablerVersion))
                    {
                        var mirrorVersion = ComponentManagementService.StripDlssEnablerMirrorTag(enablerVersion);
                        dlssEnablerCacheDir = componentService.GetDlssEnablerMirrorCachePath(mirrorVersion);
                        if (!componentService.IsDlssEnablerMirrorCached(mirrorVersion))
                        {
                            try
                            {
                                Dispatcher.UIThread.Post(() =>
                                {
                                    if (btnInstall != null) btnInstall.IsEnabled = false;
                                    if (btnInstallManual != null) btnInstallManual.IsEnabled = false;
                                    if (btnUninstall != null) btnUninstall.IsEnabled = false;
                                    if (cmbOptiVersion != null) cmbOptiVersion.IsEnabled = false;
                                    if (bdProgress != null) bdProgress.IsVisible = true;
                                    if (prgDownload != null) prgDownload.IsIndeterminate = false;
                                    if (txtProgressState != null) txtProgressState.Text = $"Downloading DLSS Enabler v{mirrorVersion}...";
                                });
                                var dlssEnablerProgress = new Progress<double>(p =>
                                    Dispatcher.UIThread.Post(() => { if (prgDownload != null) prgDownload.Value = p; }));
                                dlssEnablerCacheDir = await componentService.DownloadDlssEnablerMirrorAsync(mirrorVersion, dlssEnablerProgress);
                            }
                            catch (Exception ex)
                            {
                                var title = Host.String("TxtError", "Error");
                                await new ConfirmDialog(Host.Owner, title, ex.Message).ShowDialog<object>(Host.Owner);
                                return;
                            }
                            finally
                            {
                                Dispatcher.UIThread.Post(() =>
                                {
                                    if (prgDownload != null) prgDownload.IsIndeterminate = false;
                                    if (bdProgress != null) bdProgress.IsVisible = false;
                                    if (btnInstall != null) btnInstall.IsEnabled = true;
                                    if (btnInstallManual != null) btnInstallManual.IsEnabled = true;
                                    if (btnUninstall != null) btnUninstall.IsEnabled = true;
                                    if (cmbOptiVersion != null) cmbOptiVersion.IsEnabled = true;
                                });
                            }
                        }
                    }
                    else
                    {
                        dlssEnablerCacheDir = componentService.GetDlssEnablerCachePath(enablerVersion);
                    }
                }

                // Re-show progress here: the DLSS Enabler Mirror download above (if it ran) hides
                // bdProgress and re-enables the buttons in its own finally block, which otherwise
                // leaves the UI looking idle while the file-copy/hash install step below still runs.
                Dispatcher.UIThread.Post(() =>
                {
                    if (btnInstall != null) btnInstall.IsEnabled = false;
                    if (btnInstallManual != null) btnInstallManual.IsEnabled = false;
                    if (btnUninstall != null) btnUninstall.IsEnabled = false;
                    if (cmbOptiVersion != null) cmbOptiVersion.IsEnabled = false;
                    if (bdProgress != null) bdProgress.IsVisible = true;
                    if (prgDownload != null) prgDownload.IsIndeterminate = true;
                    if (txtProgressState != null)
                    {
                        var extractFormat = Host.String("TxtExtractingFormat", "Extracting and installing v{0}...");
                        txtProgressState.Text = string.Format(extractFormat, optiscalerVersion);
                    }
                });

                string? resolvedGameDir = null;
                try
                {
                    resolvedGameDir = await installService.InstallOptiScalerAsync(Host.Game, optiCacheDir, injectionMethod,
                                                    installFakenvapi, fakeCacheDir,
                                                    installNukemFG, nukemCacheDir,
                                                    optiscalerVersion: optiscalerVersion,
                                                    overrideGameDir: overrideGameDir,
                                                    profile: selectedProfile,
                                                    isRdna4: isRdna4, isRdna2: isRdna2,
                                                    installStreamline: installStreamline,
                                                    streamlineCachePath: streamlineCacheDir,
                                                    ensureFakenvapiIfMissing: isNightlyChannel,
                                                    installDlssEnabler: mfgWithEnabler,
                                                    dlssEnablerCachePath: dlssEnablerCacheDir,
                                                    installRenodx: installRenodx,
                                                    renodxAddonCachePath: renodxAddonPath ?? "",
                                                    gpu: preferredGpuForFsr4,
                                                    dxgiSpoofing: selectedSpoofing);
                }
                catch (Exception instEx) when ((instEx.Message.Contains("corrupt or incomplete") || instEx.Message.Contains("not found in the downloaded package")) && !retryDone &&
                    // A custom-imported OptiScaler version has no remote source to redownload from —
                    // retrying here would only delete the user's imported archive and immediately fail
                    // again (now via DownloadOptiScalerAsync's custom-version branch), surfacing a
                    // misleading "check your internet connection" error instead of the real one below.
                    !(Host.CustomVersions.Contains(optiscalerVersion) && !instEx.Message.Contains("Fakenvapi", StringComparison.OrdinalIgnoreCase) && !instEx.Message.Contains("NukemFG", StringComparison.OrdinalIgnoreCase)))
                {
                    retryDone = true;
                    DebugWindow.Log($"[Install] Detected corrupt cache. Missing files. Triggering auto-retry...");

                    if (instEx.Message.Contains("Fakenvapi", StringComparison.OrdinalIgnoreCase))
                    {
                        if (Directory.Exists(fakeCacheDir)) try { Directory.Delete(fakeCacheDir, true); } catch (Exception delEx) { DebugWindow.Log($"[Install] Failed to delete Fakenvapi cache: {delEx.Message}"); }
                    }
                    else if (instEx.Message.Contains("NukemFG", StringComparison.OrdinalIgnoreCase))
                    {
                        if (Directory.Exists(nukemCacheDir)) try { Directory.Delete(nukemCacheDir, true); } catch (Exception delEx) { DebugWindow.Log($"[Install] Failed to delete NukemFG cache: {delEx.Message}"); }
                    }
                    else
                    {
                        if (Directory.Exists(optiCacheDir)) try { Directory.Delete(optiCacheDir, true); } catch (Exception delEx) { DebugWindow.Log($"[Install] Failed to delete OptiScaler cache: {delEx.Message}"); }
                    }

                    Dispatcher.UIThread.Post(() => { if (prgDownload != null) { prgDownload.Value = 0; prgDownload.IsIndeterminate = true; } });
                    goto RetryFullInstall;
                }

                var installedComponents = "OptiScaler";
                if (installFakenvapi) installedComponents += " + Fakenvapi";
                if (installNukemFG) installedComponents += " + NukemFG";
                if (installRenodx) installedComponents += " + RenoDX";

                // ── FSR 4 Swap DLL injection ────────────────────────────────────────
                if (injectExtras && !string.IsNullOrEmpty(selectedExtrasVersion))
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (bdProgress != null) bdProgress.IsVisible = true;
                        if (txtProgressState != null) txtProgressState.Text = $"Downloading FSR 4 Swap v{selectedExtrasVersion}...";
                        if (prgDownload != null) prgDownload.IsIndeterminate = false;
                    });

                    string extrasDllPath;
                    List<(string TargetPath, string SourceContentPath)> filesToInject = new();
                    try
                    {
                        var extrasProgress = new Progress<double>(p =>
                            Dispatcher.UIThread.Post(() => { if (prgDownload != null) prgDownload.Value = p; }));

                        extrasDllPath = await componentService.DownloadExtrasDllAsync(selectedExtrasVersion, extrasProgress);

                        var packagedFiles = await componentService.GetExtrasPackagedFileNamesAsync(selectedExtrasVersion, extrasProgress);
                        var gameDirForSwap = resolvedGameDir ?? installService.DetermineInstallDirectory(Host.Game) ?? Host.Game.InstallPath;

                        if (packagedFiles.Count > 0)
                        {
                            var cacheDir = componentService.GetExtrasDllCachePath(selectedExtrasVersion);
                            var candidates = Fsr4Int8DllHelper.BuildSwapCandidates(GameInstallationService.ResolveExtrasRoot(gameDirForSwap), cacheDir, packagedFiles);

                            if (candidates.Count > 1 && componentService.Config.Fsr4SwapAskEveryTime)
                            {
                                Dispatcher.UIThread.Post(() => { if (bdProgress != null) bdProgress.IsVisible = false; });
                                var options = candidates.Select(c => (
                                    FileName: System.IO.Path.GetFileName(c.TargetPath),
                                    EffectLabel: Fsr4Int8DllHelper.GetEffectDisplayName(System.IO.Path.GetFileName(c.SourceContentPath)),
                                    ExistsAtDestination: File.Exists(c.TargetPath)
                                )).ToList();

                                var chosen = await Host.ShowFsr4SwapSelectionAsync(options);
                                if (chosen == null || chosen.Count == 0) goto SkipExtras; // Cancelled

                                candidates = candidates
                                    .Where(c => chosen.Contains(System.IO.Path.GetFileName(c.TargetPath), StringComparer.OrdinalIgnoreCase))
                                    .ToList();

                                Dispatcher.UIThread.Post(() =>
                                {
                                    if (bdProgress != null) bdProgress.IsVisible = true;
                                    if (prgDownload != null) prgDownload.IsIndeterminate = true;
                                });
                            }
                            else if (candidates.Count > 1)
                            {
                                candidates = Fsr4Int8DllHelper.FilterCandidatesByDefaultKeys(candidates, componentService.Config.Fsr4SwapDefaultFileKeys);
                                if (candidates.Count == 0)
                                {
                                    Dispatcher.UIThread.Post(() => { if (bdProgress != null) bdProgress.IsVisible = false; });
                                    await new ConfirmDialog(Host.Owner, Host.String("TxtError", "Error"),
                                        Host.String("TxtFsr4SwapNoDefaultsConfigured",
                                            "No files are selected in FSR 4 Swap Options (Settings). Check at least one file there, or switch it back to \"Ask me every time\".")
                                    ).ShowDialog<object>(Host.Owner);
                                    goto SkipExtras;
                                }
                            }

                            filesToInject = candidates;
                        }
                        else
                        {
                            var destPath = System.IO.Path.Combine(gameDirForSwap, System.IO.Path.GetFileName(extrasDllPath));
                            filesToInject.Add((destPath, extrasDllPath));
                        }
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.UIThread.Post(() => { if (bdProgress != null) bdProgress.IsVisible = false; });
                        await new ConfirmDialog(Host.Owner, "Warning",
                            $"FSR 4 Swap DLL download failed (OptiScaler was still installed):\n{ex.Message}").ShowDialog<object>(Host.Owner);
                        goto SkipExtras;
                    }

                    // Copy DLL into the actual game install directory (overwrite the placeholder)
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (txtProgressState != null) txtProgressState.Text = "Injecting FSR 4 Swap DLL...";
                        if (prgDownload != null) { prgDownload.IsIndeterminate = true; }
                    });

                    try
                    {
                        await Task.Run(() =>
                        {
                            var installSvc = Host.Installations;
                            var gameDir = resolvedGameDir ?? installSvc.DetermineInstallDirectory(Host.Game) ?? Host.Game.InstallPath;

                            foreach (var file in filesToInject)
                            {
                                if (!File.Exists(file.SourceContentPath))
                                    throw new Exception("Installation failed because the FSR 4 Swap package is corrupt or incomplete.");
                                installSvc.InjectExtrasDll(Host.Game, gameDir, file.TargetPath, file.SourceContentPath);
                                DebugWindow.Log($"[ExtrasInject] Copied DLL to {file.TargetPath} and set version to {selectedExtrasVersion}");
                            }

                            if (selectedExtrasNeedsInt8Fallback)
                            {
                                var customAmdxc64Path = componentService.GetCachedCustomAmdxc64Path(selectedExtrasVersion);
                                if (customAmdxc64Path != null)
                                    installSvc.InstallCustomAmdxc64(gameDir, customAmdxc64Path);
                                // The forcing keys are specific to the INT8 fallback path.
                                installSvc.ConfigureFsr4IntFallback(gameDir, isRdna4, isRdna2);
                            }
                            Host.Game.Fsr4ExtraVersion = selectedExtrasVersion;
                        });
                    }
                    catch (Exception ex) when ((ex is FileNotFoundException || ex.Message.Contains("corrupt or incomplete")) && !retryDone)
                    {
                        retryDone = true;
                        DebugWindow.Log($"[Install] Detected corrupt FSR 4 Swap cache. Triggering auto-retry...");
                        try { if (File.Exists(extrasDllPath)) File.Delete(extrasDllPath); } catch (Exception delEx) { DebugWindow.Log($"[Install] Failed to delete FSR 4 Swap cache: {delEx.Message}"); }
                        Dispatcher.UIThread.Post(() => { if (prgDownload != null) { prgDownload.Value = 0; prgDownload.IsIndeterminate = true; } });
                        goto RetryFullInstall;
                    }

                    Dispatcher.UIThread.Post(() =>
                    {
                        if (prgDownload != null) prgDownload.IsIndeterminate = false;
                        if (bdProgress != null) bdProgress.IsVisible = false;
                    });

                    installedComponents += " + FSR 4 Swap";
                }
                else
                {
                    Host.Game.Fsr4ExtraVersion = null;
                }
            SkipExtras:

                // ── OptiPatcher install ───────────────────────────────────────────
                if (installOptiPatcher && !string.IsNullOrEmpty(selectedOptiPatcherVersion))
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (bdProgress != null) bdProgress.IsVisible = true;
                        if (txtProgressState != null) txtProgressState.Text = Host.String("TxtDownloadingOptiPatcher", "Downloading OptiPatcher...");
                        if (prgDownload != null) { prgDownload.IsIndeterminate = false; prgDownload.Value = 0; }
                    });

                    try
                    {
                        var optiPatcherProgress = new Progress<double>(p =>
                            Dispatcher.UIThread.Post(() => { if (prgDownload != null) prgDownload.Value = p; }));

                        var optiPatcherAsiPath = await componentService.DownloadOptiPatcherAsync(selectedOptiPatcherVersion, optiPatcherProgress);

                        Dispatcher.UIThread.Post(() =>
                        {
                            if (txtProgressState != null) txtProgressState.Text = Host.String("TxtInstallingOptiPatcher", "Installing OptiPatcher...");
                            if (prgDownload != null) prgDownload.IsIndeterminate = true;
                        });

                        await Task.Run(() =>
                        {
                            var installSvc = Host.Installations;
                            var gameDir = overrideGameDir ?? resolvedGameDir ?? installSvc.DetermineInstallDirectory(Host.Game) ?? Host.Game.InstallPath;

                            installSvc.InstallAsiPlugin(gameDir, optiPatcherAsiPath);

                            // Re-run the spoofing override now that OptiPatcher.asi actually exists
                            // on disk: InstallOptiScaler's own ApplySpoofingSettings call (Step 2.5)
                            // ran BEFORE Host.Owner block copied the .asi, so its "Nukem needs Dxgi=true on
                            // OptiPatcher games" check always saw no OptiPatcher installed yet and
                            // left Dxgi=auto untouched.
                            installSvc.ApplySpoofingSettings(Host.Game, selectedSpoofing, gameDir);
                        });

                        installedComponents += " + OptiPatcher";
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.UIThread.Post(() => { if (bdProgress != null) bdProgress.IsVisible = false; });
                        await new ConfirmDialog(Host.Owner, "Warning",
                            $"OptiPatcher installation failed (OptiScaler was still installed):\n{ex.Message}").ShowDialog<object>(Host.Owner);
                    }
                    finally
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (prgDownload != null) prgDownload.IsIndeterminate = false;
                            if (bdProgress != null) bdProgress.IsVisible = false;
                        });
                    }
                }

                // ── XeFGUnlock install (Intel Xe FG multiplier > x2) ────────────────
                if (installXeFGUnlock)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (bdProgress != null) bdProgress.IsVisible = true;
                        if (txtProgressState != null) txtProgressState.Text = Host.String("TxtDownloadingXeFGUnlock", "Downloading XeSS MFG unlock plugin...");
                        if (prgDownload != null) { prgDownload.IsIndeterminate = false; prgDownload.Value = 0; }
                    });

                    try
                    {
                        // Empty resolves to latest inside DownloadXeFGUnlockAsync, which fetches
                        // the release list on demand when the startup one never landed.
                        var xeFGUnlockVersion = componentService.LatestXeFGUnlockVersion ?? "";

                        var xeFGUnlockProgress = new Progress<double>(p =>
                            Dispatcher.UIThread.Post(() => { if (prgDownload != null) prgDownload.Value = p; }));

                        var xeFGUnlockAsiPath = await componentService.DownloadXeFGUnlockAsync(xeFGUnlockVersion, xeFGUnlockProgress);

                        Dispatcher.UIThread.Post(() =>
                        {
                            if (txtProgressState != null) txtProgressState.Text = Host.String("TxtInstallingXeFGUnlock", "Installing XeSS MFG unlock plugin...");
                            if (prgDownload != null) prgDownload.IsIndeterminate = true;
                        });

                        await Task.Run(() =>
                        {
                            var installSvc = Host.Installations;
                            var gameDir = overrideGameDir ?? resolvedGameDir ?? installSvc.DetermineInstallDirectory(Host.Game) ?? Host.Game.InstallPath;
                            installSvc.InstallAsiPlugin(gameDir, xeFGUnlockAsiPath);
                        });

                        installedComponents += " + XeFGUnlock";
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.UIThread.Post(() => { if (bdProgress != null) bdProgress.IsVisible = false; });
                        await new ConfirmDialog(Host.Owner, "Warning",
                            $"XeSS MFG unlock plugin installation failed (OptiScaler was still installed):\n{ex.Message}").ShowDialog<object>(Host.Owner);
                    }
                    finally
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (prgDownload != null) prgDownload.IsIndeterminate = false;
                            if (bdProgress != null) bdProgress.IsVisible = false;
                        });
                    }
                }

                // ── DLSS FG for RTX 20/30, into the folder OptiScaler just went into ──────
                if (await Host.RunDlssgSm86InstallStepAsync(overrideGameDir ?? resolvedGameDir, showToast: false))
                    installedComponents += " + " + Host.String("TxtDlssgSm86Title", "DLSS FG (RTX 20/30)");

                // "Mod + OptiScaler": AMD-NR-bridge goes last, over every OptiScaler.ini layer above.
                // If it can't be applied, a fresh mod install is rolled back like any other failure of
                // Host.Owner half (OptiScaler itself stays installed).
                var bridgeGameDir = overrideGameDir ?? resolvedGameDir ?? Host.Installations.DetermineInstallDirectory(Host.Game) ?? Host.Game.InstallPath;
                if (!await Host.ApplyAmdNrBridgeAfterIniWriteAsync(bridgeGameDir))
                    await RollbackFreshDanielModAsync(danielFreshThisRun, moddedInstallSucceeded, danielFreshGameDir);

                moddedInstallSucceeded = true;
                Host.NeedsScan = true;
                Host.UpdateStatus();
                Host.LoadComponents();

                // Explicitly hide progress
                Dispatcher.UIThread.Post(() =>
                {
                    if (bdProgress != null) bdProgress.IsVisible = false;
                });

                var successFormat = Host.String("TxtInstallSuccessFormat", "{0} installed successfully!");
                // Fire-and-forget: ShowToastAsync runs its own multi-second fade loop before returning,
                // and awaiting it here would delay the Wine-override reminder dialog right below until
                // the toast finished animating, instead of both appearing together.
                SafeFireAndForget.Run(() => Host.ShowToastAsync(string.Format(successFormat, installedComponents)), context: nameof(RunAsync));

                await ConfirmDialog.VerifyIniAfterInstallAsync(Host.Owner,
                    overrideGameDir ?? resolvedGameDir ?? Host.Installations.DetermineInstallDirectory(Host.Game) ?? Host.Game.InstallPath);

                // Linux with the NR mod installed: OptiScaler now runs alongside it, so the game's
                // Steam launch options get the swapchain-queue variable and a native override for
                // OptiScaler's proxy DLL in front of the fork's wrapper (the rest is kept).
                if (!_platform.IsWindows() && Host.Game.IsDlssNrOnAmdInstalled &&
                    !string.IsNullOrEmpty(Host.Game.DlssNrLinuxWrapperLaunchCommand))
                {
                    await LinuxNrInstallHelper.ApplyLaunchOptionsAsync(Host.Owner, Host.Game, injectionMethod);
                }
            }
            catch (Exception ex)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (bdProgress != null) bdProgress.IsVisible = false;
                    if (btnInstall != null) btnInstall.IsEnabled = true;
                    if (btnInstallManual != null) btnInstallManual.IsEnabled = true;
                    if (btnUninstall != null) btnUninstall.IsEnabled = true;
                    if (cmbOptiVersion != null) cmbOptiVersion.IsEnabled = true;
                });
                await new ConfirmDialog(Host.Owner, "Error", $"Installation failed: {ex.Message}").ShowDialog<object>(Host.Owner);
            }
            finally
            {
                // Covers every early "return" between here and the try above (manual-install folder
                // picker cancelled, corrupt-artifact prompt cancelled, "no version selected", etc.) as
                // well as any exception already handled by the catch — one guard instead of patching
                // each exit point by hand.
                await RollbackFreshDanielModAsync(danielFreshThisRun, moddedInstallSucceeded, danielFreshGameDir);
            }
        }
        finally
        {
            IsRunning = false;
        }
    }

    private sealed record PendingModOutcome(
        bool Continue, bool DanielFreshThisRun, string? DanielFreshGameDir, string? LinuxModeBGameDir)
    {
        public static readonly PendingModOutcome Stop = new(false, false, null, null);
    }

    /// <summary>Handles the pending "Setup NR" install (Mode A / Mode B) before the normal OptiScaler flow.</summary>
    private async Task<PendingModOutcome> RunPendingModStageAsync(bool isManualMode)
    {
        bool danielFreshThisRun = false;
        string? danielFreshGameDir = null;
        string? linuxModeBGameDir = null;
        if (!string.IsNullOrEmpty(Host.Game.PendingDlssNrOnAmdMode))
        {
            var isModeB = Host.Game.PendingDlssNrOnAmdMode == "daniel-and-opti";
            bool danielSucceeded;

            // Weights (+ whatever else Mode B's installer produces) are machine-invariant once
            // generated once — see DlssNrOnAmdService's Mode B output cache notes. Skip staging and
            // running danielblnc's installer altogether when we already have that output cached.
            // Windows only: guentra's Linux fork (see ExecuteLinuxWrapperInstallAsync) has to
            // run per-game every time regardless — it generates a per-game launch.sh script, so
            // there is nothing game-invariant to reuse the way there is for danielblnc's own exe.
            var cachedModeBGameDir = isModeB ? Host.ResolveDanielModGameDir() : null;
            if (_platform.IsWindows() && isModeB && cachedModeBGameDir != null && Host.DlssNr.IsModeBOutputCached())
            {
                // Outside Host.Owner method's own try/catch (that one only wraps the shared OptiScaler
                // install further below) — a locked target file (e.g. the game is currently
                // running and has last install's dbghelp.dll loaded) would otherwise throw straight
                // out of Host.Owner button click with no visible error at all.
                try
                {
                    danielSucceeded = Host.DlssNr.TryUseCachedModeBOutput(Host.Game, cachedModeBGameDir, Host.Game.PendingDlssNrOnAmdVersion ?? "");
                }
                catch (Exception ex)
                {
                    DebugWindow.Log($"[SetupNr] Could not reuse cached Mode B output: {ex.Message}");
                    await new ConfirmDialog(Host.Owner, Host.String("TxtError", "Error"),
                        string.Format(Host.String("TxtSetupNrReuseWeightsCacheFailedFormat",
                            "Could not reuse the cached weights: {0}\n\nIs the game currently running? Close it and try again."), ex.Message),
                        isAlert: true).ShowDialog<object>(Host.Owner);
                    danielSucceeded = false;
                }
            }
            else if (!_platform.IsWindows())
            {
                // danielblnc's own installer is a native Windows .exe whose HIP-based GPU check
                // can never pass under Wine (see context/dlssnr-on-amd-linux-setup.md) — on Linux,
                // guentra/DLSS-NR-on-AMD-Linux's unofficial fork is run instead, fully headless.
                var linuxResult = await Host.ExecuteLinuxWrapperInstallAsync(isModeB, isManualMode);
                danielSucceeded = linuxResult.Success;
                linuxModeBGameDir = linuxResult.GameDir;
            }
            else if (isManualMode && !DlssNrOnAmdService.HasGuiInstaller(Host.Game.PendingDlssNrOnAmdVersion))
            {
                if (await Host.DownloadAndStageDanielModAsync(Host.Game.PendingDlssNrOnAmdVersion ?? "") == null) return PendingModOutcome.Stop;
                var wizard = new DlssNrOnAmdWizardWindow(Host.Owner, Host.Game, Host.Game.PendingDlssNrOnAmdVersion ?? "", isModeB);
                await wizard.ShowDialog<bool>(Host.Owner);
                danielSucceeded = wizard.Succeeded;
                if (!danielSucceeded)
                {
                    // Closed (X, or the weights marker never showed up) without finishing — the
                    // staged exe never means it's installed, so clean it up now instead of leaving
                    // it for the user to notice and clear manually via "Cancel Setup NR install".
                    await Host.CancelStagedDanielModInstallAsync();
                }
            }
            else
            {
                danielSucceeded = await Host.RunDanielModAutoInstallAsync(isModeB);
            }

            // Re-derive the lock from whatever's left instead of assuming success unlocked things
            // (both paths above clear PendingDlssNrOnAmdMode on success, either outcome).
            Host.SetOptiScalerControlsLocked(_platform.IsWindows() && Host.Game.PendingDlssNrOnAmdMode == "daniel-only");
            if (!danielSucceeded) return PendingModOutcome.Stop;

            if (!isModeB)
            {
                Host.UpdateStatus();
                // Fire-and-forget, same reasoning as the OptiScaler success toast further below:
                // ShowToastAsync's fade animation would otherwise delay the launch-command dialog.
                SafeFireAndForget.Run(() => Host.ShowToastAsync(Host.String("TxtSetupNrDanielInstalledDone", "danielblnc's mod installed successfully.")), context: nameof(RunPendingModStageAsync));

                // FSR 4 DLL Swap doesn't touch OptiScaler at all — no D3D12/DXGI proxy, no Present
                // hook, just a passive drop-in replacement of the game's own FidelityFX upscaler
                // DLL (amd_fidelityfx_dx12.dll/amdxcffx64.dll/amdxc64.dll) — so unlike OptiScaler
                // itself it isn't locked out by "daniel-only" (see OptiScalerOptionPanelNames'
                // notes on why). Run it here too if the user picked a version, passing the exact
                // folder the mod was just installed into rather than letting ExecuteDllSwapAsync
                // re-resolve it: on Linux under Manual Install that could otherwise land on a
                // different folder than the one just picked for the mod, splitting the install.
                var cmbExtrasVersionDanielOnly = Host.FindControl<ComboBox>("CmbExtrasVersion");
                var selectedExtrasTagDanielOnly = (cmbExtrasVersionDanielOnly?.SelectedItem as ComboBoxItem)?.Tag?.ToString();
                if (!string.IsNullOrEmpty(selectedExtrasTagDanielOnly) &&
                    !selectedExtrasTagDanielOnly.Equals("none", StringComparison.OrdinalIgnoreCase))
                {
                    // On Windows the mod's own folder is always DetermineInstallDirectory anyway
                    // (Windows never offers a manual folder picker for the mod step itself — see
                    // DownloadAndStageDanielModAsync/DlssNrOnAmdWizardWindow), so re-resolving it
                    // here matches exactly. On Linux, linuxModeBGameDir is the fork's own resolved
                    // folder for Host.Owner run (auto or manually picked).
                    var modGameDirForExtras = !_platform.IsWindows() ? linuxModeBGameDir : Host.ResolveDanielModGameDir();
                    await Host.ExecuteDllSwapAsync(isManualMode, selectedExtrasTagDanielOnly, modGameDirForExtras);
                }

                // Mode A on Linux has no further OptiScaler step to fall through to (unlike Mode
                // B below), so Host.Owner is the one place to hand the user guentra's launch command —
                // it needs no WINEDLLOVERRIDES of its own (the fork's own launch.sh already
                // sets everything its DLLs need internally).
                if (!_platform.IsWindows() && !string.IsNullOrEmpty(Host.Game.DlssNrLinuxWrapperLaunchCommand))
                    await LinuxNrInstallHelper.ApplyLaunchOptionsAsync(Host.Owner, Host.Game);
                return PendingModOutcome.Stop;
            }

            // Reached only for Mode B, past its own success check above — everything from here on
            // needs the rollback guard declared at the top of Host.Owner method. On Linux Host.Owner must be
            // the fork's own resolved folder (linuxModeBGameDir), not the always-auto-detected
            // cachedModeBGameDir — the two can differ under Manual Install.
            danielFreshThisRun = true;
            danielFreshGameDir = !_platform.IsWindows() ? linuxModeBGameDir : cachedModeBGameDir;

            // Mode B: the mod is in place — make sure AMD-NR-bridge is downloaded before falling
            // through to the normal OptiScaler install below (whatever channel/version is picked in
            // CmbOptiVersion); it is applied right after that install. Windows only: on Linux the
            // fork runs alongside OptiScaler without it (see AmdNrBridgeService.LinuxModSettings).
            if (_platform.IsWindows() && !await Host.PrepareAmdNrBridgeVersionAsync())
            {
                await RollbackFreshDanielModAsync(
                    danielFreshThisRun: true, moddedInstallSucceeded: false, danielFreshGameDir);
                return PendingModOutcome.Stop;
            }
        }
        return new PendingModOutcome(true, danielFreshThisRun, danielFreshGameDir, linuxModeBGameDir);
    }

    /// <summary>Undoes a freshly-committed Mode B mod half when the OptiScaler half never finishes.</summary>
    private async Task RollbackFreshDanielModAsync(
        bool danielFreshThisRun, bool moddedInstallSucceeded, string? danielFreshGameDir)
    {
        if (!danielFreshThisRun || moddedInstallSucceeded || danielFreshGameDir == null) return;
        try
        {
            if (_platform.IsWindows())
                Host.DlssNr.RestoreFromManifest(danielFreshGameDir);
            else
                await Host.UninstallLinuxForkAsync(danielFreshGameDir);
            var rolledBackVersion = Host.Game.DlssNrOnAmdVersion;
            Host.Game.IsDlssNrOnAmdInstalled = false;
            Host.Game.DlssNrOnAmdVersion = null;
            Host.Game.InstalledDlssNrOnAmdMode = null;
            Host.Game.AmdNrBridgeVersion = null;
            // The selector still shows "Mod + OptiScaler" and nothing is installed any more, so
            // that's a pending install again — restore it, otherwise the retry would skip the
            // mod step entirely (ExecuteInstallAsync keys off Host.Owner field) and install only
            // OptiScaler while claiming success.
            Host.Game.PendingDlssNrOnAmdMode = "daniel-and-opti";
            Host.Game.PendingDlssNrOnAmdVersion = rolledBackVersion;
            DebugWindow.Log("[SetupNr] OptiScaler half of \"Mod + OptiScaler\" didn't complete — rolled back the daniel mod files placed moments ago.");
        }
        catch (Exception rbEx) { DebugWindow.Log($"[SetupNr] Rollback of daniel mod files failed: {rbEx.Message}"); }
    }

}
