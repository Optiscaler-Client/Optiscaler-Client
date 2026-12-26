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
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia.Controls;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using OptiscalerClient.Services.DlssNr;

namespace OptiscalerClient.Services
{
    public sealed record DlssNrOnAmdRelease(string Version, string DownloadUrl, string AssetName, string? Sha256);

    /// <summary>Which originals the manifest uninstall could not restore. When this list is not
    /// empty the backup store is kept on disk, because it is the only remaining copy.</summary>
    public sealed record DlssNrRestoreOutcome(IReadOnlyList<string> FailedRestores)
    {
        public bool BackupRetained => FailedRestores.Count > 0;
    }

    /// <summary>Local disk cache of danielblnc/DLSS-NR-on-AMD's release list, so a fresh app launch
    /// doesn't have to hit api.github.com again for something that changes rarely — see
    /// DlssNrOnAmdService.GetReleasesAsync.</summary>
    public class DlssNrOnAmdReleasesCache
    {
        public DateTime LastUpdated { get; set; } = DateTime.MinValue;
        public List<DlssNrOnAmdRelease> Releases { get; set; } = new();
    }

    /// <summary>
    /// Lists, downloads and stages danielblnc/DLSS-NR-on-AMD's setup.exe (the standalone AMD Neural
    /// Rendering mod — see context gathered across this conversation for how it relates to the
    /// OptiScaler "Setup NR" experimental feature). Also owns the single, machine-wide cache of the
    /// user's own nvngx_dlssnr.dll: that file is only ever asked for once, reused for every future
    /// game, and never leaves the user's machine (local convenience caching, not redistribution —
    /// unlike a community build bundling pre-converted weights, see
    /// GameInstallationService.RedistributionRestrictedFileNames).
    /// </summary>
    public class DlssNrOnAmdService
    {
        private const string RepoOwner = "danielblnc";
        private const string RepoName = "DLSS-NR-on-AMD";
        private const string SetupExeName = "dlssnr_on_amd_setup.exe";
        public const string StagedExeFileName = SetupExeName;
        private const string CachedNvngxFileName = "nvngx_dlssnr.dll";
        public const string WeightsMarkerFileName = "dlssnr_on_amd_weights.bin";

        /// <summary>v0.3.3 replaced the console installer with a graphical one (Tauri/WebView2):
        /// there are no stdin prompts left to drive, so these versions are never automated — the
        /// user installs through the installer's own window (see RunGuiInstallAsync). It still writes
        /// the same weights file and offers the same proxy DLL names.</summary>
        public static bool HasGuiInstaller(string? version)
        {
            var m = Regex.Match(version ?? "", @"\d+(\.\d+)+");
            return m.Success && Version.TryParse(m.Value, out var v) && v >= new Version(0, 3, 3);
        }

        // Written by the mod's DLL at game runtime — troubleshooting logs, and (dlssnr_amd_pass*.dll)
        // the per-GPU "pass" shader binaries it bakes from the weights the first time the game
        // actually launches with the mod loaded — not by the setup.exe run, or by TryUseCachedModeBOutput
        // copying the cache into a new game. They never exist yet when SaveDanielModManifest/
        // TryUseCachedModeBOutput snapshot or list the game folder right after install/reuse finishes,
        // so they can never be captured as "created" files the normal way. Names are unambiguous
        // (nothing else in a game folder is called this), so RestoreFromManifest always sweeps for
        // them directly instead of relying on the manifest.
        private static readonly string[] RuntimeArtifactFileNames =
            { "dlssnr_on_amd.log", "amd_presr.log", "amd_bridge.log", "dlssnr_on_amd.ini", WeightsMarkerFileName };
        private const string RuntimePassFileGlob = "dlssnr_amd_pass*.dll";
        // "Dump next frame" (Enter in the mod's overlay) writes several hundred MB of these
        // next to the game exe. Nothing tracks them: they appear long after any install.
        private const string RuntimeDumpFileGlob = "dlssnr_*.raw";

        private readonly string _cacheDir;
        private readonly string _nvngxCacheDir;
        private readonly BackupStoreService _backupStore = new();
        private readonly IDiagnosticSink _log = AppServices.Diagnostics;
        private readonly IReleaseCatalog _releases;
        private readonly IReleaseDownloader _downloads;
        private readonly IModeBOutputCache _modeBCache;
        private readonly IExternalInstallerRunner _installerRunner;
        private readonly IDialogService _dialogs;
        private readonly ILocalizationService _localization;
        private readonly IPlatformGuard _platform;

        /// <summary>Production constructor. UI seams default to headless implementations; the View
        /// layer supplies its own through the overload once the dialog resources are wired.</summary>
        public DlssNrOnAmdService()
            : this(new HeadlessDialogService(), new FallbackLocalizationService(), new PlatformGuard())
        {
        }

        public DlssNrOnAmdService(
            IDialogService dialogs, ILocalizationService localization, IPlatformGuard platform,
            IDiagnosticSink? diagnostics = null)
        {
            _log = diagnostics ?? AppServices.Diagnostics;
            _dialogs = dialogs ?? new HeadlessDialogService();
            _localization = localization ?? new FallbackLocalizationService();
            _platform = platform ?? new PlatformGuard();

            var baseDir = AppPaths.GetAppDataRoot();
            _cacheDir = Path.Combine(baseDir, "Cache", "DlssNrOnAmd");
            _nvngxCacheDir = Path.Combine(baseDir, "Cache", "DlssNr");
            var modeBCacheDir = Path.Combine(baseDir, "Cache", "DlssNrModeBOutput");
            var releasesCacheFile = Path.Combine(baseDir, "dlssnr_on_amd_releases_cache.json");

            var policy = new DlssNrOnAmdReleasePolicy();
            Func<System.Net.Http.HttpClient> httpClient = () => NetworkService.GetHttpClient();
            _releases = new ReleaseCatalog(policy, httpClient, _log, releasesCacheFile);
            _downloads = new ReleaseDownloader(_releases, policy, httpClient, _log, _cacheDir);
            _modeBCache = new ModeBOutputCache(modeBCacheDir, WeightsMarkerFileName, StagedExeFileName,
                CachedNvngxFileName, _backupStore, _log);
            _installerRunner = new ExternalInstallerRunner(_log, _platform);
        }

        // ── nvngx_dlssnr.dll — asked once, cached for every future install ──────────────

        public string CachedNvngxDlssNrPath => Path.Combine(_nvngxCacheDir, CachedNvngxFileName);

        public bool IsNvngxDlssNrCached() => File.Exists(CachedNvngxDlssNrPath);

        /// <summary>Copies the user-picked nvngx_dlssnr.dll into the shared cache. Call once, ever
        /// (per machine) — every subsequent "Setup NR" run reuses <see cref="CachedNvngxDlssNrPath"/>.</summary>
        public void ImportNvngxDlssNr(string sourcePath)
        {
            if (!File.Exists(sourcePath))
                throw new FileNotFoundException("Selected file does not exist.", sourcePath);

            Directory.CreateDirectory(_nvngxCacheDir);
            File.Copy(sourcePath, CachedNvngxDlssNrPath, overwrite: true);
            _log.Log($"[DlssNrOnAmd] Cached nvngx_dlssnr.dll ({new FileInfo(CachedNvngxDlssNrPath).Length} bytes)");
        }

        /// <summary>Removes the cached nvngx_dlssnr.dll (Manage Local Versions' dedicated page — see
        /// CacheManagementWindow.RenderNvngxDlssNr). Only affects the machine-wide cache; games that
        /// already installed the mod keep their own copy untouched (see RestoreFromManifest for
        /// uninstalling those).</summary>
        public void DeleteCachedNvngx()
        {
            if (File.Exists(CachedNvngxDlssNrPath)) File.Delete(CachedNvngxDlssNrPath);
        }

        /// <summary>File version reported by the cached nvngx_dlssnr.dll's own metadata (e.g.
        /// "310.8.0.0", matching what danielblnc's installer itself prints when it recognises the
        /// file) — null if nothing is cached or the file has no version resource.</summary>
        public string? GetCachedNvngxVersion()
        {
            if (!IsNvngxDlssNrCached()) return null;
            try
            {
                // GameAnalyzerService.GetFileVersion already handles the normalization (comma vs dot,
                // ProductVersion vs FileVersion preference) and, on Linux, falls back to manually
                // parsing the PE resource section — .NET's FileVersionInfo alone can't read Windows PE
                // version resources there (same issue this project hit for OptiScaler's own version
                // badge), so relying on it directly here just showed "?" instead of a real version.
                var version = GameAnalyzerService.GetFileVersion(CachedNvngxDlssNrPath);
                return string.IsNullOrWhiteSpace(version) || version == "0.0.0.0" ? null : version;
            }
            catch (Exception ex)
            {
                _log.Log($"[DlssNrOnAmd] Could not read nvngx_dlssnr.dll version: {ex.Message}");
                return null;
            }
        }

        // ── "Mode B output" cache — weights + whatever came with them ──
        //
        // Confirmed (by hashing dlssnr_on_amd_weights.bin generated on 3 different games with the same
        // GPU) that the weights file is derived purely from the input nvngx_dlssnr.dll, not the game,
        // so the whole output of a successful install (whichever proxy DLL name the installer ended up
        // using) can be cached once and replayed into future game folders, skipping danielblnc's
        // installer (and its weight conversion) entirely from then on.
        //
        // Seeded from the FIRST successful install of either mode (see TryFinishInstall) — but only
        // ever *consumed* by Mode B ("daniel-and-opti"), which always answers the installer's proxy-DLL
        // prompt with the same fixed name ("dbghelp"), so its own fresh runs are guaranteed to produce
        // output identical to whatever got cached. Mode A ("daniel-only") never reuses this cache for
        // itself — its proxy DLL name isn't fixed by us, so a second daniel-only install can't assume
        // its own output would match what's cached — it always runs the real installer again; the point
        // of caching from it is purely to let a *later* Mode B install on another game skip its run.

        public bool IsModeBOutputCached() => _modeBCache.IsCached();

        /// <summary>Path to the cached, already-converted dlssnr_on_amd_weights.bin (only meaningful
        /// when IsModeBOutputCached() is true) — lets a caller hand pre-converted weights straight to
        /// the Linux fork (its --weights flag) instead of the raw nvngx_dlssnr.dll (--nvidia-dll),
        /// which re-derives them via a conversion step that also hash-checks the DLL against one known
        /// "standard" release and rejects any other legitimate distribution of the same version.</summary>
        public string CachedModeBWeightsPath => _modeBCache.WeightsPath;

        /// <summary>Total size of the cached Mode B output, for display in Manage Local Versions.</summary>
        public long GetModeBOutputCacheSize() => _modeBCache.GetSize();

        /// <summary>Removes the cached Mode B output (Manage Local Versions' nvngx_dlssnr.dll page).
        /// Only affects the machine-wide cache; games that already installed the mod keep their own
        /// copy untouched. The next "Mod + OptiScaler" install on any game regenerates it by running
        /// danielblnc's installer again.</summary>
        public void DeleteModeBOutputCache() => _modeBCache.Delete();

        /// <summary>Caches every file a just-finished install produced (either mode), except the
        /// setup.exe and nvngx_dlssnr.dll copies (already cached independently, and not part of the
        /// game-invariant output). Called once, right after a real (non-cached) install succeeds.</summary>
        private void CacheModeBOutput(InstallSession session, string danielVersion)
            => _modeBCache.CacheFrom(session, danielVersion);

        /// <summary>Skips staging/running danielblnc's installer entirely by copying the cached Mode B
        /// output straight into this game's folder (see CacheModeBOutput). Backs up any pre-existing
        /// top-level DLL a cached file would collide with, same as a real install session would.
        /// Returns false (caller falls back to the normal install) if nothing is cached yet.</summary>
        public bool TryUseCachedModeBOutput(Game game, string gameDir, string danielVersion)
            => _modeBCache.TryApply(game, gameDir, danielVersion, gameDir + "::dlssnr");

        // ── Release listing (GitHub Releases API, newest-first as returned by GitHub) ──

        public Task<List<DlssNrOnAmdRelease>> GetReleasesAsync(bool forceRefresh = false)
            => _releases.GetReleasesAsync(forceRefresh);

        // ── Download + cache ─────────────────────────────────────────────────────────

        public string CacheRootPath => _downloads.CacheRootPath;
        public string GetCachePath(string version) => _downloads.GetCachePath(version);
        public string GetCachedExePath(string version) => _downloads.GetCachedAssetPath(version);
        public bool IsCached(string version) => _downloads.IsCached(version);

        public void DeleteCache(string version) => _downloads.DeleteCache(version);

        public List<string> GetDownloadedVersions() => _downloads.GetDownloadedVersions();

        /// <summary>True while a download for this version is in progress (started by any caller,
        /// e.g. Setup NR's background download) — used by Manage Local Versions to show status.</summary>
        public bool IsDownloading(string version) => _downloads.IsDownloading(version);

        /// <summary>Downloads the setup.exe for the given version if not already cached. Verifies
        /// against the release's published SHA256 when one was found (integrity, not authenticity —
        /// see the "mini security check" notes in the Setup NR plan). Never overwrites an existing
        /// cached copy silently on a hash mismatch: throws instead, so a corrupted/tampered download
        /// is never staged into a game folder. Concurrent calls for the same version share one task.</summary>
        public Task<string> DownloadAsync(string version, IProgress<double>? progress = null)
            => _downloads.DownloadAsync(version, progress);

        // ── Staging (the interactive part is never automated, see Setup NR plan) ──

        /// <summary>Copies the cached setup.exe (and the cached nvngx_dlssnr.dll, if present) into
        /// the game folder and tags the exe with Mark-of-the-Web so Windows Defender/SmartScreen treat
        /// it exactly as a browser download would. Does NOT launch it — Process.Start from within this
        /// app tripped Defender's real-time AV check and got the file quarantined outright, with no
        /// recovery short of restoring it from quarantine; the user double-clicking it themselves from
        /// Explorer goes through the normal, recoverable "Windows protected your PC" flow instead.
        /// Returns the staged exe's path so the caller can point the user at it.</summary>
        public string Stage(string version, string gameDir)
        {
            var cachedExe = GetCachedExePath(version);
            if (!File.Exists(cachedExe))
                throw new FileNotFoundException("Setup.exe is not cached for this version. Download it first.", cachedExe);

            var stagedExe = Path.Combine(gameDir, SetupExeName);
            File.Copy(cachedExe, stagedExe, overwrite: true);
            ApplyMarkOfTheWeb(stagedExe);

            if (IsNvngxDlssNrCached())
            {
                var stagedNvngx = Path.Combine(gameDir, CachedNvngxFileName);
                if (!File.Exists(stagedNvngx))
                    File.Copy(CachedNvngxDlssNrPath, stagedNvngx, overwrite: false);
            }

            _log.Log($"[DlssNrOnAmd] Staged {stagedExe}");
            return stagedExe;
        }

        // ── Install session tracking (shared by the manual wizard and the headless auto-install) ──

        /// <summary>Opaque handle for one daniel-mod install attempt — the before/after snapshot and
        /// backup-key needed to later diff what changed and save an InstallationManifest. Local state
        /// (not fields on this service instance) so a single DlssNrOnAmdService instance can track
        /// multiple installs without them colliding.</summary>
        public sealed class InstallSession : ModInstallSession
        {
            internal InstallSession(
                string gameDir,
                string manifestStoreKey,
                IReadOnlyDictionary<string, (long Size, DateTime WriteUtc)> beforeSnapshot,
                BackupStoreService backupStore,
                IDiagnosticSink log)
                : base(gameDir, manifestStoreKey, beforeSnapshot, StagedExeFileName,
                    CachedNvngxFileName, backupStore, log)
            {
            }
        }

        /// <summary>Snapshots the game folder and backs up every pre-existing top-level DLL (so a proxy
        /// DLL choice that happens to collide with one of the game's own is restorable later) — call
        /// once right before the installer actually runs (after Stage()'s own copy), whether that run
        /// is driven by hand (the wizard) or automated (RunAutomatedInstallAsync).</summary>
        public InstallSession BeginInstallSession(string gameDir)
        {
            var session = ModInstallSession.Create(gameDir, gameDir + "::dlssnr", StagedExeFileName,
                CachedNvngxFileName, _backupStore, _log);
            return new InstallSession(session.GameDir, session.ManifestStoreKey,
                session.BeforeSnapshot, _backupStore, _log);
        }

        /// <summary>Checks for the weights marker and, if present, saves the InstallationManifest and
        /// records the mod as installed on <paramref name="game"/>. Returns false (no error, this is
        /// the normal "not done yet" state) when the marker isn't there yet — safe to call repeatedly
        /// while polling.</summary>
        public bool TryFinishInstall(InstallSession session, Game game, string danielVersion, bool isModeB)
        {
            var markerPath = Path.Combine(session.GameDir, WeightsMarkerFileName);
            if (!File.Exists(markerPath)) return false;

            // The marker has to have been produced by THIS run. It used to be enough that the file
            // existed, so a weights file left behind by an earlier install (or by a run this app
            // gave up on and never cleaned up) made the very first poll succeed: the wizard closed
            // itself a second after opening and reported an install nobody had performed, recording
            // whichever version happened to be selected rather than what is actually on disk.
            if (!session.IsMarkerFromThisSession(WeightsMarkerFileName)) return false;

            session.SaveManifest();
            // Seed the cache from whichever mode finishes first (see the cache's own comment above
            // IsModeBOutputCached) — only Mode B ever consumes it, but Mode A's output is just as
            // usable as a future Mode B install's starting point.
            if (!IsModeBOutputCached()) CacheModeBOutput(session, danielVersion);

            // Resolve the pending mode regardless of outcome — the wizard step is "used up" either
            // way, a failed OptiScaler/bridge step shouldn't leave a stale pending flag prompting a repeat.
            game.PendingDlssNrOnAmdMode = null;
            game.PendingDlssNrOnAmdVersion = null;

            // Mode B (daniel-and-opti): the weights are generated — the caller (ManageGameWindow's
            // Install button) is expected to fall through to its own normal InstallOptiScaler
            // afterwards once it sees this return true, then apply AMD-NR-bridge — we only run
            // danielblnc's setup here.
            game.IsDlssNrOnAmdInstalled = true;
            game.DlssNrOnAmdVersion = danielVersion;
            game.InstalledDlssNrOnAmdMode = isModeB ? "daniel-and-opti" : "daniel-only";
            return true;
        }

        // ── Headless automated install ("Auto Install") ──────────────────────────────
        //
        // Drives danielblnc's installer through its two known interactive prompts (confirmed against a
        // real transcript) via a redirected, hidden process — no window, no visible console at all:
        //   1) "Use this folder? [Y/n]" → "y"
        //   2) "...Press Enter to accept, or type another name (...):" for the proxy DLL → blank/Enter
        //      for mode A (any name works), or "dbghelp" for mode B (OptiScaler will claim dxgi.dll for
        //      itself, so daniel's mod needs a different one — dbghelp is always in the offered list).
        // Everything after that (weight conversion, then a "Done... Press Enter to close." prompt) runs
        // unattended and needs no more input from us — success is determined purely by the weights
        // marker appearing on disk, so once it does, the process is killed outright rather than waited
        // on to close itself gracefully. An earlier version tried to also answer that final "Press
        // Enter to close" prompt for a clean exit, on a timeout/best-effort basis if it didn't see that
        // exact text in time — but any failure along that path (an exception, or the 15-minute grace
        // deadline simply lapsing) left the child running with nothing left to kill it, which held the
        // exe file locked indefinitely (only released when the whole app — and with it every handle to
        // the child — finally exited). Killing it the moment we know the mod is installed removes that
        // whole failure class instead of trying to enumerate every way "wait for a graceful exit" could
        // go wrong.
        //
        // Reads with ReadAsync into a char buffer rather than ReadLine — these prompts don't end in a
        // newline, so a line-based read would hang forever. Exactly one ReadAsync is ever in flight on
        // the stream at a time (a pending read is reused across poll ticks, never abandoned and
        // replaced) — StreamReader throws if a second call starts before the first completes, which
        // silently killed an earlier version of this loop the first time a real gap in the installer's
        // output (e.g. during "Converting weights...") exceeded the poll tick.
        private enum AutomationStage { WaitFolder, WaitDllName, Draining }

        /// <summary>RequiresElevation is its own outcome (not just Failed) because it isn't really a
        /// failure of the automation itself — the game folder (e.g. under Program Files) needs
        /// administrator rights, and a headless CreateProcess launch can never silently elevate the way
        /// a visible ShellExecute one can. The caller needs to know this specifically so it doesn't
        /// also reset an unrelated, just-confirmed Defender exclusion (see
        /// ManageGameWindow.RunDanielModAutoInstallAsync) — this has nothing to do with Defender at
        /// all.</summary>
        public enum AutomatedInstallResult { Success, Failed, RequiresElevation }

        /// <summary>Attempts a fully automated install. Returns Success once the weights marker is
        /// detected (the mod is installed and <paramref name="game"/>'s fields are updated — same
        /// outcome as a successful manual run; the child process is killed at that point rather than
        /// waited on to exit on its own, see the class notes above). Returns RequiresElevation if the
        /// staged exe's own manifest demands admin rights (ERROR_ELEVATION_REQUIRED — CreateProcess
        /// can't silently elevate, unlike a visible ShellExecute launch), or Failed if the known prompts
        /// couldn't be driven in time (installer changed, unexpected state) or the weights marker never
        /// showed up within the overall timeout — the process is killed in every non-Success case, never
        /// left running. Never shows any UI; the caller decides what to tell the user on failure (e.g.
        /// "use Manual Install instead").</summary>
        public async Task<AutomatedInstallResult> RunAutomatedInstallAsync(Game game, string gameDir, string danielVersion, bool isModeB)
        {
            var session = BeginInstallSession(gameDir);
            var result = await _installerRunner.RunAutomatedInstallAsync(
                Path.Combine(gameDir, StagedExeFileName),
                gameDir,
                Path.Combine(gameDir, WeightsMarkerFileName),
                isModeB,
                Path.GetFileName(game.ExecutablePath),
                () => Task.FromResult(TryFinishInstall(session, game, danielVersion, isModeB)));
            return result switch
            {
                ExternalInstallerResult.Success => AutomatedInstallResult.Success,
                ExternalInstallerResult.RequiresElevation => AutomatedInstallResult.RequiresElevation,
                _ => AutomatedInstallResult.Failed,
            };
        }

        /// <summary>v0.3.3+ (HasGuiInstaller): opens danielblnc's graphical installer for the user and
        /// waits in the background — no window of ours — until it produces the weights file (true) or
        /// every installer process is gone without it (false: the user closed it before finishing).
        /// Launched directly only when the Defender exclusion is in place, otherwise the folder opens
        /// with the exe selected (see Stage's notes on why). Watches processes by name rather than the
        /// launched handle because the installer may relaunch itself elevated.</summary>
        public Task<bool> RunGuiInstallAsync(Game game, string gameDir, string danielVersion, bool isModeB)
        {
            var session = BeginInstallSession(gameDir);
            return _installerRunner.RunGuiInstallAsync(
                Path.Combine(gameDir, StagedExeFileName),
                gameDir,
                Path.Combine(gameDir, WeightsMarkerFileName),
                game.DlssNrDefenderExclusionAdded,
                () => Task.FromResult(TryFinishInstall(session, game, danielVersion, isModeB)));
        }

        /// <summary>Picks which numbered executable the installer prompt refers to; kept here as the
        /// service's own helper so existing callers don't have to know about the runner.</summary>
        private static string PickGameExecutableChoice(string promptText, string? expectedExeFileName)
            => ExternalInstallerRunner.PickGameExecutableChoice(promptText, expectedExeFileName);

        /// <summary>Deletes every file the install session's manifest (ModInstallSession.SaveManifest) recorded as
        /// created during the daniel-only install, and restores whatever it backed up as overwritten —
        /// the uninstall counterpart, reusing the same storeKey convention (gameDir + "::dlssnr") so it
        /// never collides with OptiScaler's own manifest for the same game folder. No-op if no manifest
        /// was ever saved (e.g. install never actually completed).</summary>
        public void RestoreFromManifest(string gameDir)
            => RestoreFromManifestWithOutcome(gameDir);

        /// <summary>Same as <see cref="RestoreFromManifest"/>, but returns the originals that could
        /// not be restored so the caller can tell the user the backup was kept for a retry.</summary>
        public DlssNrRestoreOutcome RestoreFromManifestWithOutcome(string gameDir)
            => ModInstallSession.RestoreFromManifest(
                gameDir,
                gameDir + "::dlssnr",
                _backupStore,
                _log,
                RuntimeArtifactFileNames,
                RuntimePassFileGlob,
                RuntimeDumpFileGlob);

        /// <summary>Deletes the mod's own runtime-only log/pass-shader artifacts from a game folder.
        /// Never tracked by any install manifest — this app's own for danielblnc's Windows installer,
        /// or the Linux fork's own transactional journal (see DlssNrLinuxWrapperService.
        /// RunUninstallAsync) — since they're only ever created later, once the game actually runs
        /// with the mod loaded, well after either install finishes. Safe to call after any uninstall
        /// path, regardless of which one produced them; a no-op if none exist.</summary>
        public static void SweepRuntimeArtifacts(string gameDir)
            => ModInstallSession.SweepRuntimeArtifacts(
                gameDir, RuntimeArtifactFileNames, RuntimePassFileGlob, RuntimeDumpFileGlob,
                AppServices.Diagnostics);

        // ── Quick Install / Bulk Install headless orchestration ─────────────────────────
        //
        // ManageGameWindow.ExecuteInstallAsync drives this same sequence interactively (wizard,
        // status text, per-step dialogs). Quick Install and Bulk Install have no room for that — this
        // is the single shared "do it with as few prompts as possible" version both call instead of
        // each re-implementing the sequence. The only prompts it ever shows are the two genuinely
        // unavoidable ones: picking nvngx_dlssnr.dll the very first time ever, and (only on that same
        // first-ever run, before anything is cached) the Windows Defender exclusion offer. Every
        // later call, for any game, takes the instant cached path and shows nothing at all.

        public enum QuickPathResult { NotApplicable, Skipped, Failed, Success }

        /// <summary>Installs the AMD DLSS Neural Rendering mod for <paramref name="mode"/>
        /// ("daniel-only" or "daniel-and-opti") on <paramref name="game"/> with as few prompts as
        /// possible, for Quick Install / Bulk Install. Returns NotApplicable when there's nothing to
        /// do (mode is "none"/unrecognized, or the game already has the mod), Skipped when the user
        /// declined the one unavoidable prompt (caller should fall back to a plain OptiScaler
        /// install), or Success/Failed once an install was actually attempted. On Success for
        /// "daniel-and-opti", Game.AmdNrBridgeVersion is set to the AMD-NR-bridge release to use: the
        /// caller installs its own normally-configured OptiScaler version (never as dbghelp.dll, which
        /// the mod uses) and then calls AmdNrBridgeService.EnsureAppliedAsync.</summary>
        /// <param name="danielVersionOverride">Release picked in the calling window (Bulk Install's
        /// own Setup NR selector) instead of the one pinned in Settings. Null falls back to the
        /// pinned default, then to latest.</param>
        /// <param name="bridgeVersionOverride">Same, for AMD-NR-bridge.</param>
        public async Task<QuickPathResult> InstallForQuickPathAsync(
            Window owner, Game game, string mode, ComponentManagementService componentService,
            string? danielVersionOverride = null, string? bridgeVersionOverride = null)
        {
            if (mode != "daniel-only" && mode != "daniel-and-opti") return QuickPathResult.NotApplicable;
            if (game.IsDlssNrOnAmdInstalled) return QuickPathResult.NotApplicable;

            var isModeB = mode == "daniel-and-opti";

            // Linux: bulacha3's fork instead of danielblnc's Windows installer — same flow as Manage
            // (LinuxNrInstallHelper). The pinned version only applies when it's a fork release (a
            // danielblnc tag pinned on Windows isn't one); otherwise the latest.
            if (!_platform.IsWindows)
            {
                var pinned = danielVersionOverride ?? componentService.Config.DefaultDlssNrOnAmdDanielVersion;
                var forkReleases = await AppServices.DlssNrLinux.GetReleasesAsync();
                if (!string.IsNullOrEmpty(pinned) && !forkReleases.Any(r => string.Equals(r.Version, pinned, StringComparison.OrdinalIgnoreCase)))
                    pinned = null;
                var (ok, _) = await Helpers.LinuxNrInstallHelper.InstallAsync(owner, game, pinned, isModeB);
                if (ok) return QuickPathResult.Success;
                return IsNvngxDlssNrCached() ? QuickPathResult.Failed : QuickPathResult.Skipped;
            }

            var gameDir = AppServices.Installations.DetermineInstallDirectory(game);
            if (string.IsNullOrEmpty(gameDir)) return QuickPathResult.Failed;

            if (!IsNvngxDlssNrCached())
            {
                // The View-owned dialog service casts the opaque owner back to its Window.
                await _dialogs.ShowNvngxPickerAsync(owner, game, "", isModeB);
                if (!IsNvngxDlssNrCached())
                {
                    _log.Log("[SetupNr] Quick path: nvngx_dlssnr.dll still not provided — skipping the mod for this game.");
                    return QuickPathResult.Skipped;
                }
            }

            // Prefer the version pinned in Settings (ManageDefaultVersionsWindow's Modded-mode
            // combos) over "whatever's newest right now" — falls back to latest when unset, or when
            // the pinned one no longer exists in the current release list.
            var releases = await GetReleasesAsync();
            var pinnedDaniel = danielVersionOverride ?? componentService.Config.DefaultDlssNrOnAmdDanielVersion;
            var danielVersion = (!string.IsNullOrEmpty(pinnedDaniel) &&
                    releases.Any(r => string.Equals(r.Version, pinnedDaniel, StringComparison.OrdinalIgnoreCase)))
                ? pinnedDaniel
                : releases.FirstOrDefault()?.Version;
            if (string.IsNullOrEmpty(danielVersion))
            {
                _log.Log("[SetupNr] Quick path: no danielblnc/DLSS-NR-on-AMD release available.");
                return QuickPathResult.Failed;
            }

            // Mode B: download AMD-NR-bridge up front so a missing/broken release fails before the
            // mod touches the game folder. It is applied by the caller, after OptiScaler.
            string? bridgeVersion = null;
            if (isModeB)
            {
                var bridgeService = AppServices.AmdNrBridge;
                bridgeVersion = await bridgeService.ResolveVersionAsync(bridgeVersionOverride ?? componentService.Config.DefaultAmdNrBridgeVersion);
                if (string.IsNullOrEmpty(bridgeVersion))
                {
                    _log.Log("[SetupNr] Quick path: no GoldenNights/AMD-NR-bridge release available.");
                    return QuickPathResult.Failed;
                }
                try
                {
                    await bridgeService.DownloadAsync(bridgeVersion);
                }
                catch (Exception ex)
                {
                    _log.Log($"[SetupNr] Quick path: AMD-NR-bridge download failed: {ex.Message}");
                    return QuickPathResult.Failed;
                }
            }

            if (isModeB && IsModeBOutputCached())
            {
                var ok = TryUseCachedModeBOutput(game, gameDir, danielVersion);
                _log.Log($"[SetupNr] Quick path: reused cached Mode B output for '{gameDir}' -> {(ok ? "success" : "failed")}.");
                if (ok) game.AmdNrBridgeVersion = bridgeVersion;
                return ok ? QuickPathResult.Success : QuickPathResult.Failed;
            }

            // First-ever run on this machine (or Mode A, which is never cached) — stage and run the
            // real installer. Offers the Defender exclusion once, up front, same copy as
            // ManageGameWindow.OfferDanielModDefenderExclusionAsync; does not replicate that window's
            // reactive "retry once after a SmartScreen block" path — acceptable here because every
            // later call for any game takes the cached branch above and never reaches this again.
            try
            {
                await DownloadAsync(danielVersion);
                Stage(danielVersion, gameDir);
            }
            catch (Exception ex)
            {
                _log.Log($"[SetupNr] Quick path: could not download/stage danielblnc's installer: {ex.Message}");
                return QuickPathResult.Failed;
            }

            // OperatingSystem.IsWindows() keeps the platform analyzer happy around the
            // Windows-only Defender helper; IPlatformGuard remains the service's decision seam.
            if (_platform.IsWindows && OperatingSystem.IsWindows() && !game.DlssNrDefenderExclusionAdded)
            {
                var answer = await _dialogs.ShowDefenderExclusionOfferAsync(
                    owner,
                    _localization.GetString("TxtSetupNrDefenderExclusionOfferTitle", "Windows Defender exclusion"),
                    _localization.GetString("TxtSetupNrDefenderExclusionOfferMsg",
                        "danielblnc's installer is unsigned, so Defender may flag it. If you trust it, click \"Add exclusion\" (needs admin permission). Otherwise, add the exclusion yourself and press \"Continue\"."),
                    _localization.GetString("TxtSetupNrAddExclusionOnlyBtn", "Add exclusion"),
                    _localization.GetString("TxtSetupNrDefenderExclusionContinueBtn", "Continue"));
                if (answer.Choice == DefenderExclusionChoice.ThirdButton)
                {
                    game.DlssNrDefenderExclusionAdded = true;
                    game.DlssNrDefenderExclusionVerified = false;
                }
                else if (answer.Confirmed)
                {
                    game.DlssNrDefenderExclusionAdded = await WindowsDefenderExclusionHelper.TryAddExclusionsAsync(
                        Path.Combine(gameDir, StagedExeFileName), CacheRootPath);
                    game.DlssNrDefenderExclusionVerified = game.DlssNrDefenderExclusionAdded;
                }
                else
                {
                    _log.Log("[SetupNr] Quick path: user declined the Defender exclusion — skipping the mod for this game.");
                    return QuickPathResult.Skipped;
                }
            }

            var installed = HasGuiInstaller(danielVersion)
                ? await RunGuiInstallAsync(game, gameDir, danielVersion, isModeB)
                : await RunAutomatedInstallAsync(game, gameDir, danielVersion, isModeB) == AutomatedInstallResult.Success;
            if (!installed) return QuickPathResult.Failed;
            if (isModeB) game.AmdNrBridgeVersion = bridgeVersion;
            return QuickPathResult.Success;
        }

        /// <summary>Walks the exception (and any InnerException) looking for the ERROR_VIRUS_INFECTED
        /// signature — either the Win32 code itself or the message text, since callers wrap the
        /// original Win32Exception and the wrapping shape isn't guaranteed to preserve NativeErrorCode
        /// cleanly across every .NET/Windows version. Lives here (rather than in whichever window
        /// happens to trigger the download/copy) since it's about interpreting failures of this
        /// service's own operations.</summary>
        public static bool IsSmartScreenBlock(Exception? ex)
        {
            for (; ex != null; ex = ex.InnerException)
            {
                if (ex is System.ComponentModel.Win32Exception win32ex && win32ex.NativeErrorCode == 1260)
                    return true;
                if (ex.Message.Contains("virus", StringComparison.OrdinalIgnoreCase) ||
                    ex.Message.Contains("potentially unwanted software", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        /// <summary>Writes the NTFS Zone.Identifier alternate data stream that marks a file as
        /// downloaded from the internet — the same marker a browser writes, which is what actually
        /// arms Windows Defender/SmartScreen's "downloaded file" checks on execution. A plain
        /// HttpClient download has no such marker and silently skips those checks otherwise.</summary>
        private static void ApplyMarkOfTheWeb(string filePath)
        {
            try
            {
                File.WriteAllText(filePath + ":Zone.Identifier", "[ZoneTransfer]\r\nZoneId=3\r\n");
            }
            catch (Exception ex)
            {
                // Best effort — not all filesystems/configurations support ADS (e.g. non-NTFS volumes).
                AppServices.Diagnostics.Log($"[DlssNrOnAmd] Could not apply Mark-of-the-Web to '{filePath}': {ex.Message}");
            }
        }
    }
}
