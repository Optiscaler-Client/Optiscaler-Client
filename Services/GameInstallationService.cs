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
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using OptiscalerClient.Services.Installation;

namespace OptiscalerClient.Services
{
    public class GameInstallationService
    {
        private readonly IDiagnosticSink _diagnostics = AppServices.Diagnostics;

        private const string BackupFolderName = InstallationArtifactCatalog.BackupFolderName;
        private const string ManifestFileName = InstallationArtifactCatalog.ManifestFileName;

        private readonly BackupStoreService _backupStore = AppServices.Backups;
        private readonly IBackupRestoreCoordinator _backups;
        private readonly IInstallationOrchestrator _orchestrator;
        private readonly IGameLayoutResolver _layout;
        private readonly IInstallationIniEditor _ini;
        private readonly IResidualArtifactCleaner _cleaner;

        private static readonly string[] KnownOptiscalerArtifacts = InstallationArtifactCatalog.KnownOptiscalerArtifacts;
        private static readonly string[] KnownPluginAsiFileNames = InstallationArtifactCatalog.KnownPluginAsiFileNames;
        private static readonly string[] KnownOptiscalerDirectories = InstallationArtifactCatalog.KnownOptiscalerDirectories;
        private const string AgilitySdkDirectoryName = InstallationArtifactCatalog.AgilitySdkDirectoryName;

        public GameInstallationService() : this(new InstallationOrchestrator()) { }

        /// <summary>Injectable seam used by AppTests to drive install steps and failures.</summary>
        public GameInstallationService(IInstallationOrchestrator orchestrator, IDiagnosticSink? diagnostics = null)
        {
            _diagnostics = diagnostics ?? AppServices.Diagnostics;
            _orchestrator = orchestrator;
            _backups = new BackupRestoreCoordinator(_backupStore);
            _layout = new GameLayoutResolver();
            _ini = new InstallationIniEditor(IniVerificationPolicy.Shared);
            _cleaner = new ResidualArtifactCleaner(_backups, _layout);
        }

        /// <summary>Resolves every directory inside <paramref name="parentDir"/> whose name matches
        /// <paramref name="name"/> case-insensitively (usually zero or one; two when a case-variant
        /// alias exists, see <see cref="EnsureAgilitySdkCasingAlias"/>), deepest-safe order not
        /// required since they are siblings.
        ///
        /// OptiScaler's own packages are not consistent: stable 0.9.x ships "D3D12_Optiscaler"
        /// while nightly ships "OptiScaler\D3D12_OptiScaler" (capital S). Windows does not care,
        /// but Directory.Exists is case-sensitive on Linux, so the hardcoded spelling matched only
        /// one of the two and uninstall silently left the other behind.
        ///
        /// Enumerates file system ENTRIES, not directories, on purpose: once uninstall removes the
        /// real folder, the alias EnsureAgilitySdkCasingAlias created becomes a dangling symlink,
        /// and .NET then reports it as neither a directory nor existing (Directory.Exists = false,
        /// EnumerateDirectories skips it, File.Exists = true). Enumerating entries and keeping
        /// anything that is a directory OR a link is what still sees it — otherwise the alias is
        /// invisible to the very sweep meant to remove it and survives the uninstall.</summary>
        internal static IEnumerable<string> ResolveKnownDirectoriesIgnoreCase(string parentDir, string name) =>
            GameLayoutResolver.ResolveKnownDirectoriesIgnoreCase(parentDir, name);

        internal static bool IsLink(string path) => InstallationFileOps.IsLink(path);

        public static readonly string[] SensitiveArtifacts = InstallationArtifactCatalog.SensitiveArtifacts;

        private static string? GetShadowedRootCopy(string gameDir, string destPath) =>
            new GameLayoutResolver().GetShadowedRootCopy(gameDir, destPath);

        private static bool IsProvablyOurFfxCopy(InstallationManifest? manifest, string gameDir, string relativePath) =>
            GameLayoutResolver.IsProvablyOurFfxCopy(manifest, gameDir, relativePath);

        /// <summary>Installs OptiScaler and returns the resolved game directory the files were placed in,
        /// so callers installing additional components (FSR 4 Swap, OptiPatcher) reuse the same directory
        /// instead of re-running directory detection independently.</summary>
        public string InstallOptiScaler(Game game, string cachePath, string injectionDllName = "dxgi.dll",
                                     bool installFakenvapi = false, string fakenvapiCachePath = "",
                                     bool installNukemFG = false, string nukemFGCachePath = "",
                                     string? optiscalerVersion = null,
                                     string? overrideGameDir = null,
                                     OptiScalerProfile? profile = null,
                                     bool isRdna4 = false, bool isRdna2 = false,
                                     bool installStreamline = false, string streamlineCachePath = "",
                                     bool ensureFakenvapiIfMissing = false,
                                     bool installDlssEnabler = false, string dlssEnablerCachePath = "",
                                     bool installRenodx = false, string renodxAddonCachePath = "",
                                     GpuInfo? gpu = null, string dxgiSpoofing = "auto")
        {
            var plan = new InstallationPlan
            {
                Game = game,
                CachePath = cachePath,
                InjectionDllName = injectionDllName,
                InstallFakenvapi = installFakenvapi,
                FakenvapiCachePath = fakenvapiCachePath,
                InstallNukemFG = installNukemFG,
                NukemFGCachePath = nukemFGCachePath,
                OptiscalerVersion = optiscalerVersion,
                OverrideGameDir = overrideGameDir,
                Profile = profile,
                IsRdna4 = isRdna4,
                IsRdna2 = isRdna2,
                InstallStreamline = installStreamline,
                StreamlineCachePath = streamlineCachePath,
                EnsureFakenvapiIfMissing = ensureFakenvapiIfMissing,
                InstallDlssEnabler = installDlssEnabler,
                DlssEnablerCachePath = dlssEnablerCachePath,
                InstallRenodx = installRenodx,
                RenodxAddonCachePath = renodxAddonCachePath,
                Gpu = gpu,
                DxgiSpoofing = dxgiSpoofing
            };

            // Synchronous compatibility shim for existing tests/callers. UI code must await
            // InstallOptiScalerAsync so a long install never blocks the dispatcher thread.
            return _orchestrator.InstallAsync(plan).GetAwaiter().GetResult();
        }

        /// <summary>
        /// Async variant of <see cref="InstallOptiScaler"/> for UI callers. Prefer this from
        /// event handlers/presenters so the dispatcher thread is not blocked during file work.
        /// </summary>
        public Task<string> InstallOptiScalerAsync(Game game, string cachePath, string injectionDllName = "dxgi.dll",
                                     bool installFakenvapi = false, string fakenvapiCachePath = "",
                                     bool installNukemFG = false, string nukemFGCachePath = "",
                                     string? optiscalerVersion = null,
                                     string? overrideGameDir = null,
                                     OptiScalerProfile? profile = null,
                                     bool isRdna4 = false, bool isRdna2 = false,
                                     bool installStreamline = false, string streamlineCachePath = "",
                                     bool ensureFakenvapiIfMissing = false,
                                     bool installDlssEnabler = false, string dlssEnablerCachePath = "",
                                     bool installRenodx = false, string renodxAddonCachePath = "",
                                     GpuInfo? gpu = null, string dxgiSpoofing = "auto")
        {
            var plan = new InstallationPlan
            {
                Game = game,
                CachePath = cachePath,
                InjectionDllName = injectionDllName,
                InstallFakenvapi = installFakenvapi,
                FakenvapiCachePath = fakenvapiCachePath,
                InstallNukemFG = installNukemFG,
                NukemFGCachePath = nukemFGCachePath,
                OptiscalerVersion = optiscalerVersion,
                OverrideGameDir = overrideGameDir,
                Profile = profile,
                IsRdna4 = isRdna4,
                IsRdna2 = isRdna2,
                InstallStreamline = installStreamline,
                StreamlineCachePath = streamlineCachePath,
                EnsureFakenvapiIfMissing = ensureFakenvapiIfMissing,
                InstallDlssEnabler = installDlssEnabler,
                DlssEnablerCachePath = dlssEnablerCachePath,
                InstallRenodx = installRenodx,
                RenodxAddonCachePath = renodxAddonCachePath,
                Gpu = gpu,
                DxgiSpoofing = dxgiSpoofing
            };

            // The orchestrator's steps still perform synchronous file/hash work inline, so run the
            // whole plan off the dispatcher thread; awaiting the returned task keeps the UI responsive.
            return Task.Run(() => _orchestrator.InstallAsync(plan));
        }

        /// <summary>
        /// Applies the persisted per-game FG selection as a narrow patch over the existing INI.
        /// The existing file may have been generated from a shared profile; only keys returned by
        /// <see cref="FrameGenerationConfigurationService.BuildIniSettings"/> are overwritten.
        /// </summary>
        public void ApplyFrameGenerationSettings(Game game, string? resolvedGameDir = null, GpuInfo? gpu = null, string? optiscalerVersion = null)
        {
            if (game.FrameGenerationSettings == null)
                throw new InvalidOperationException("No per-game frame generation setting has been selected.");

            var gameDir = resolvedGameDir ?? DetermineInstallDirectory(game);
            if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir))
                throw new DirectoryNotFoundException("The game installation directory could not be resolved.");

            InstallationComponentSettings.ApplyFrameGeneration(_ini, _backups, game, gameDir, gpu, optiscalerVersion);
        }

        /// <summary>
        /// Applies the persisted per-game quality ratio as a narrow patch over the existing INI.
        /// GameControlled disables the override so the game's own quality preset remains authoritative.
        /// </summary>
        public void ApplyUpscalingQualitySettings(Game game, string? resolvedGameDir = null)
        {
            if (game.UpscalingQualitySettings == null)
                throw new InvalidOperationException("No per-game upscaling quality setting has been selected.");

            var gameDir = resolvedGameDir ?? DetermineInstallDirectory(game);
            if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir))
                throw new DirectoryNotFoundException("The game installation directory could not be resolved.");

            InstallationComponentSettings.ApplyUpscalingQuality(_ini, _backups, game, gameDir);
        }

        /// <summary>
        /// Applies the persisted per-game output-upscaler backend as a narrow patch over the existing INI.
        /// Default re-resolves the three Upscalers keys from the game's currently applied profile instead
        /// of leaving stale values from a previous selection, so live-apply and reinstall behave the same.
        /// </summary>
        public void ApplyOutputUpscalerSettings(Game game, string? resolvedGameDir = null)
        {
            if (game.OutputUpscalerSettings == null)
                throw new InvalidOperationException("No per-game output upscaler setting has been selected.");

            var gameDir = resolvedGameDir ?? DetermineInstallDirectory(game);
            if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir))
                throw new DirectoryNotFoundException("The game installation directory could not be resolved.");

            InstallationComponentSettings.ApplyOutputUpscaler(_ini, _backups, _layout, game, gameDir);
        }

        /// <summary>
        /// Applies just the OptiScaler profile's INI as a narrow patch over the existing installation —
        /// same "no DLLs touched, no re-download" shape as ApplyUpscalingQualitySettings/
        /// ApplyOutputUpscalerSettings/ApplyFrameGenerationSettings above, for the one remaining
        /// per-game setting (Profile) that previously required a full reinstall to take effect.
        /// </summary>
        public void ApplyProfileSettings(Game game, OptiScalerProfile profile, string? resolvedGameDir = null)
        {
            var gameDir = resolvedGameDir ?? DetermineInstallDirectory(game);
            if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir))
                throw new DirectoryNotFoundException("The game installation directory could not be resolved.");

            AppServices.Profiles.WriteOptiScalerIniToFile(gameDir, profile);

            var manifest = _backups.LoadManifest(game.InstallPath);
            if (manifest != null)
            {
                manifest.AppliedProfileName = profile.Name;
                _backups.SaveManifest(game.InstallPath, manifest);
            }

            _diagnostics.Log($"[Profile] Applied profile '{profile.Name}' without reinstalling for {game.Name}; restart required.");
        }

        /// <summary>
        /// Applies the GPU spoofing override as a narrow patch over the existing INI — same
        /// "no DLLs touched, no re-download" shape as ApplyProfileSettings/ApplyUpscalingQualitySettings
        /// above. Drives all four spoofing channels OptiScaler exposes together — Dxgi,
        /// StreamlineSpoofing, Vulkan and VulkanExtensionSpoofing — since games like No Man's Sky are
        /// still detected as Nvidia through Streamline/Vulkan even with Dxgi spoofing off; a selector
        /// that only touched Dxgi left the other channels on. Vulkan (the vendor spoof) and
        /// VulkanExtensionSpoofing (the Nvidia extension spoof) are separate OptiScaler keys and both
        /// need to move together with this selector.
        /// </summary>
        public void ApplySpoofingSettings(Game game, string spoofingValue, string? resolvedGameDir = null)
        {
            var gameDir = resolvedGameDir ?? DetermineInstallDirectory(game);
            if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir))
                throw new DirectoryNotFoundException("The game installation directory could not be resolved.");

            InstallationComponentSettings.ApplySpoofing(_ini, _layout, game, spoofingValue, gameDir);
        }

        /// <summary>
        /// True when there's a valid committed install to patch in place at all. This is deliberately
        /// just an existence guard — it does NOT compare current selections against the manifest.
        /// </summary>
        /// <remarks>
        /// Earlier revisions compared Profile/Upscaling Quality/Output Upscaler/Frame Generation (and
        /// their Streamline/DLSS Enabler requirements) against the manifest here, but that broke on the
        /// very first window open for an already-installed game: GameUpscalingQualitySettings/
        /// GameOutputUpscalerSettings/GameFrameGenerationSettings.AppliedAtUtc is a runtime-only marker
        /// that isn't persisted across app restarts, so ManageGameWindow's own Setup*Selector methods
        /// (seeing AppliedAtUtc == null) reset those settings to the app's configured defaults before
        /// the user has touched anything — which then never matched the manifest's real applied values,
        /// making "Update config only" appear immediately with nothing actually changed. The caller
        /// (ManageGameWindow) now compares current selections against a session baseline captured right
        /// after the window last reflected a real install instead, which is immune to that mismatch.
        /// </remarks>
        public bool CanApplyConfigOnly(Game game)
        {
            if (!game.IsOptiscalerInstalled) return false;

            var manifest = _backupStore.LoadManifest(game.InstallPath);
            return manifest != null && string.Equals(manifest.OperationStatus, "committed", StringComparison.OrdinalIgnoreCase);
        }

        public sealed record DllSwapResult(List<string> TargetFileNames, string ExtrasVersion);

        /// <summary>
        /// Replaces/copies one or more files directly in the game's root (gameDir) with the given
        /// source content, without touching OptiScaler or any other file. A target need not exist yet
        /// — e.g. Opti=None DLL-swap-only mode still copies files in even when there's nothing to
        /// replace. A genuine pre-existing original gets backed up into the same external backup
        /// store (same storeKey = game.InstallPath) InstallOptiScaler/UninstallOptiScaler use, so a
        /// later UninstallOptiScaler restores it automatically; a file that didn't exist before is
        /// tracked as created instead, so uninstall deletes it rather than "restoring" something that
        /// never existed. Works whether or not OptiScaler ever got installed on top of this in the
        /// meantime (both flags can coexist on one manifest). Multiple files (e.g. a FidelityFX SDK
        /// 2.0+ package shipping the upscaler, loader, frame generation and denoiser DLLs together)
        /// are all tracked in the same manifest/commit.
        /// </summary>
        public DllSwapResult SwapFsr4Dll(Game game, string gameDir, IReadOnlyList<(string TargetPath, string SourceContentPath)> files, string extrasVersion)
        {
            if (files.Count == 0)
                throw new ArgumentException("No files selected to swap.", nameof(files));
            foreach (var f in files)
                if (!File.Exists(f.SourceContentPath))
                    throw new FileNotFoundException($"FSR4 replacement content not found for '{Path.GetFileName(f.TargetPath)}' (download/cache missing).");

            var storeKey = game.InstallPath;

            // Reuse (don't clobber) an existing committed manifest — e.g. OptiScaler already
            // installed for this game, or a previous swap of a different target file — so this
            // operation only ever adds to the same per-game record instead of losing prior state.
            var manifest = _backupStore.LoadManifest(storeKey);
            bool hasCommittedManifest = manifest != null &&
                string.Equals(manifest.OperationStatus, "committed", StringComparison.OrdinalIgnoreCase);
            if (!hasCommittedManifest)
            {
                manifest = new InstallationManifest
                {
                    OperationId = Guid.NewGuid().ToString("N"),
                    OperationStatus = "in_progress",
                    StartedAtUtc = DateTime.UtcNow.ToString("O"),
                    InstallDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    InstalledGameDirectory = gameDir,
                    IncludesOptiscaler = false
                };
            }

            foreach (var (targetPath, sourceContentPath) in files)
            {
                CopyWithBackupTracking(manifest!, storeKey, gameDir, targetPath, sourceContentPath);
                var shadowedRootCopy = GetShadowedRootCopy(gameDir, targetPath);
                if (shadowedRootCopy != null)
                    CopyWithBackupTracking(manifest!, storeKey, gameDir, shadowedRootCopy, sourceContentPath);
            }

            var targetFileNames = files.Select(f => Path.GetFileName(f.TargetPath)).ToList();

            manifest!.IncludesDllSwap = true;
            manifest.DllSwapTargetFileName = string.Join(", ", targetFileNames);
            manifest.DllSwapExtrasVersion = extrasVersion;
            manifest.OperationStatus = "committed";
            manifest.FinishedAtUtc = DateTime.UtcNow.ToString("O");
            _backupStore.SaveManifest(storeKey, manifest);

            game.IsFsr4DllSwapped = true;
            game.Fsr4DllSwapTargetFileName = manifest.DllSwapTargetFileName;
            game.Fsr4ExtraVersion = extrasVersion;

            // Re-analyze so the UI reflects the swap immediately, same as InstallOptiScaler does.
            var analyzer = AppServices.Analyzer;
            GameAnalyzerService.InvalidateCacheForPath(game.InstallPath);
            analyzer.AnalyzeGame(game, forceRefresh: true);
            GameAnalyzerService.FlushCacheToDisk();

            _diagnostics.Log($"[DllSwap] Swapped [{manifest.DllSwapTargetFileName}] for '{game.Name}' with FSR4 v{extrasVersion}");
            return new DllSwapResult(targetFileNames, extrasVersion);
        }

        /// <summary>
        /// Copies the FSR4 DLL onto destPath as part of a normal Opti+Extras install (called right
        /// after InstallOptiScaler committed its manifest for the same game). Shares the exact backup
        /// rules SwapFsr4Dll uses for the swap-only (Opti=None) mode: a genuine pre-existing game DLL
        /// is backed up and restorable on uninstall, while a file that didn't exist before is tracked
        /// as created and simply deleted on uninstall — never "restored" from a backup that doesn't
        /// exist. Without this, a normal install with an original game DLL of the same name would be
        /// silently clobbered with no way back.
        /// <paramref name="gameDir"/> must be the game's install directory (the manifest's root), which
        /// is NOT always destPath's parent: since extras placement follows <see cref="ResolveExtrasRoot"/>,
        /// destPath can sit inside "<gameDir>\OptiScaler\". Deriving it from destPath instead recorded
        /// every swapped file under a root-relative path it never occupied, so uninstall "restored"
        /// those backups straight into the game root and left them behind.
        /// </summary>
        public void InjectExtrasDll(Game game, string gameDir, string destPath, string sourceContentPath)
        {
            var storeKey = game.InstallPath;

            var manifest = _backupStore.LoadManifest(storeKey);
            bool hasCommittedManifest = manifest != null &&
                string.Equals(manifest.OperationStatus, "committed", StringComparison.OrdinalIgnoreCase);
            if (!hasCommittedManifest)
            {
                manifest = new InstallationManifest
                {
                    OperationId = Guid.NewGuid().ToString("N"),
                    OperationStatus = "in_progress",
                    StartedAtUtc = DateTime.UtcNow.ToString("O"),
                    InstallDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    InstalledGameDirectory = gameDir,
                    IncludesOptiscaler = false
                };
            }

            CopyWithBackupTracking(manifest!, storeKey, gameDir, destPath, sourceContentPath);
            var shadowedRootCopy = GetShadowedRootCopy(gameDir, destPath);
            if (shadowedRootCopy != null)
                CopyWithBackupTracking(manifest!, storeKey, gameDir, shadowedRootCopy, sourceContentPath);

            manifest!.OperationStatus = "committed";
            manifest.FinishedAtUtc = DateTime.UtcNow.ToString("O");
            _backupStore.SaveManifest(storeKey, manifest);
        }

        private void CopyWithBackupTracking(InstallationManifest manifest, string storeKey, string gameDir, string destPath, string sourceContentPath) =>
            InstallationFileCopier.CopyWithBackupTracking(_backups, manifest, storeKey, gameDir, destPath, sourceContentPath);

        private void InstallFileWithBackupTracking(
            InstallationManifest manifest, string storeKey, string gameDir, string sourcePath, string destPath,
            string relativePath, ITransactionJournal rollbackJournal,
            HashSet<string> priorBackedUpOriginals, HashSet<string> priorCreatedByOptiScaler) =>
            InstallationFileCopier.InstallFileWithBackupTracking(
                _backups, manifest, storeKey, gameDir, sourcePath, destPath, relativePath, rollbackJournal,
                priorBackedUpOriginals, priorCreatedByOptiScaler);

        public sealed record UninstallResult(
            bool UsedLegacyFallback,
            IReadOnlyList<string> RemainingSensitiveFiles,
            IReadOnlyList<string>? FailedRestores = null);

        private static void DeleteFileWithRetry(string path, int maxAttempts = 6, int delayMs = 150) =>
            InstallationFileOps.DeleteFileWithRetry(path, maxAttempts, delayMs);

        private static void DeleteDirectoryWithRetry(string path, bool recursive, int maxAttempts = 6, int delayMs = 150) =>
            InstallationFileOps.DeleteDirectoryWithRetry(path, recursive, maxAttempts, delayMs);

        public UninstallResult UninstallOptiScaler(Game game)
        {
            // ── Determine candidate root directory ───────────────────────────────
            // We need a starting point to search for the manifest.
            string? rootDir = null;

            if (!string.IsNullOrEmpty(game.ExecutablePath))
                rootDir = Path.GetDirectoryName(game.ExecutablePath);

            if (string.IsNullOrEmpty(rootDir) && !string.IsNullOrEmpty(game.InstallPath))
                rootDir = game.InstallPath;

            if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir))
                throw new Exception($"Invalid game directory: ExecutablePath='{game.ExecutablePath}', InstallPath='{game.InstallPath}'");

            // ── Load manifest: prefer external backup store, fall back to legacy in-folder ──
            string? gameDir = null;
            string? storeKey = null; // slug key for backup store (= game.InstallPath for new installs)
            InstallationManifest? manifest = null;
            bool usingExternalStore = false;
            // Restores that failed must keep their backup on disk — it is the only copy of the
            // game's original file. Shared with the cleanup phase at the end of this method.
            var failedRestores = new List<string>();

            // Priority 1: Try to resolve gameDir from external backup store.
            var candidateDirs = new List<string>();
            if (!string.IsNullOrEmpty(game.ExecutablePath) && File.Exists(game.ExecutablePath))
                candidateDirs.Add(Path.GetDirectoryName(game.ExecutablePath)!);
            if (!string.IsNullOrEmpty(game.InstallPath) && Directory.Exists(game.InstallPath))
            {
                candidateDirs.Add(game.InstallPath);
                var phoenixCandidate = Path.Combine(game.InstallPath, "Phoenix", "Binaries", "Win64");
                if (Directory.Exists(phoenixCandidate))
                    candidateDirs.Add(phoenixCandidate);
            }

            foreach (var candidate in candidateDirs.Where(d => !string.IsNullOrEmpty(d)))
            {
                if (_backupStore.HasValidBackup(candidate!))
                {
                    storeKey = candidate;
                    manifest = _backupStore.LoadManifest(candidate!);
                    usingExternalStore = true;
                    // Resolve actual game directory from the manifest so file operations target
                    // the correct subdirectory (e.g. ..\Game\ for Elden Ring, not the root).
                    var installedDir = manifest?.InstalledGameDirectory;
                    gameDir = !string.IsNullOrEmpty(installedDir) && Directory.Exists(installedDir)
                        ? installedDir
                        : candidate;
                    _diagnostics.Log($"[Uninstall] Found external backup for '{game.Name}' at store key: {candidate}, game dir: {gameDir}");
                    break;
                }
            }

            // Priority 1b: the fixed candidate list above can only guess where OptiScaler landed.
            // The store is keyed by the directory the install actually used (resolved from the real
            // executable), so ask the store itself which of its committed backups sits under this
            // game root — see BackupStoreService.FindBackupDirUnder.
            if (!usingExternalStore)
            {
                var recordedDir = _backupStore.FindBackupDirUnder(rootDir);
                if (recordedDir != null && _backupStore.HasValidBackup(recordedDir))
                {
                    storeKey = recordedDir;
                    manifest = _backupStore.LoadManifest(recordedDir);
                    usingExternalStore = true;
                    gameDir = recordedDir;
                    _diagnostics.Log($"[Uninstall] Resolved backup for '{game.Name}' by manifest: {gameDir}");
                }
            }

            // Priority 2: Fall back to searching for legacy in-folder manifest
            if (!usingExternalStore)
            {
                string? legacyManifestPath = null;
                try
                {
                    var searchOptions = new EnumerationOptions
                    {
                        RecurseSubdirectories = true,
                        IgnoreInaccessible = true,
                        MatchCasing = MatchCasing.CaseInsensitive
                    };
                    var manifests = Directory.GetFiles(rootDir, ManifestFileName, searchOptions);
                    if (manifests.Length > 0)
                        legacyManifestPath = manifests[0];
                }
                catch (Exception ex)
                {
                    _diagnostics.Log($"[Uninstall] Legacy manifest search failed: {ex.Message}");
                }

                if (legacyManifestPath != null && File.Exists(legacyManifestPath))
                {
                    try
                    {
                        var manifestJson = File.ReadAllText(legacyManifestPath);
                        manifest = JsonSerializer.Deserialize(manifestJson, OptimizerContext.Default.InstallationManifest);
                    }
                    catch (Exception ex)
                    {
                        _diagnostics.Log($"[Uninstall] Corrupt legacy manifest at '{legacyManifestPath}': {ex.Message}");
                    }

                    if (manifest?.InstalledGameDirectory != null && Directory.Exists(manifest.InstalledGameDirectory))
                        gameDir = manifest.InstalledGameDirectory;
                    else if (legacyManifestPath != null)
                        gameDir = Path.GetDirectoryName(Path.GetDirectoryName(legacyManifestPath));
                }
            }

            // Priority 3: last-resort re-detection. DetermineInstallDirectory is the same resolver
            // the install used, so it finds non-UE layouts (Cyberpunk 2077's bind) that
            // DetectCorrectInstallDirectory — which only knows Binaries\Win64 — silently answered
            // with the game root, leaving a manifest-less uninstall deleting nothing.
            if (string.IsNullOrEmpty(gameDir))
                gameDir = DetermineInstallDirectory(game) ?? DetectCorrectInstallDirectory(rootDir);

            if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir))
                throw new Exception($"Could not determine installation directory for '{game.Name}'.");

            var backupDir = _backupStore.GetFilesDir(storeKey ?? gameDir);
            var legacyBackupDir = Path.Combine(gameDir, BackupFolderName);

            // If legacy folder exists but no external backup, migrate now (in case startup migration was skipped)
            if (!usingExternalStore && Directory.Exists(legacyBackupDir))
            {
                var legacyMPath = Path.Combine(legacyBackupDir, ManifestFileName);
                if (File.Exists(legacyMPath))
                {
                    try
                    {
                        _backupStore.MigrateFromLegacy(legacyMPath);
                        if (_backupStore.HasValidBackup(gameDir))
                        {
                            manifest = _backupStore.LoadManifest(gameDir);
                            usingExternalStore = true;
                            storeKey = gameDir; // legacy migration uses gameDir as its slug key
                            backupDir = _backupStore.GetFilesDir(gameDir);
                            _diagnostics.Log($"[Uninstall] On-demand migration completed for '{game.Name}'");
                        }
                    }
                    catch (Exception ex)
                    {
                        _diagnostics.Log($"[Uninstall] On-demand migration failed, using legacy folder directly: {ex.Message}");
                        backupDir = legacyBackupDir; // fall back to legacy folder as source
                    }
                }
            }

            bool usedLegacyFallback = manifest == null;

            if (manifest != null)
            {
                // ── Manifest-based uninstallation (precise) ───────────────────────

                // Step 1: Delete files created by install.
                // If v2 tracking is unavailable, fall back to legacy InstalledFiles list.
                var filesToDelete = manifest.FilesCreated.Count > 0
                    ? manifest.FilesCreated.Select(f => f.RelativePath)
                    : manifest.InstalledFiles;

                // The external/legacy manifest is user-editable: never trust its paths for deletes.
                foreach (var installedFile in InstallationManifestHelper.GetSafeRelativePaths(filesToDelete)
                             .Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    try
                    {
                        var filePath = Path.Combine(gameDir, installedFile);
                        if (File.Exists(filePath))
                            DeleteFileWithRetry(filePath);
                    }
                    catch (Exception ex) { _diagnostics.Log($"[Uninstall] Failed to delete '{installedFile}': {ex.Message}"); }
                }

                // Step 1b: Unconditionally remove known OptiScaler files not tracked in the manifest
                // (e.g. the FSR 4 Swap Extras DLL and OptiPatcher.asi, which are installed through
                // separate flows outside InstallOptiScaler's manifest tracking). Mirrors Step 3b below,
                // which does the same thing for known directories.
                foreach (var artifact in KnownOptiscalerArtifacts)
                {
                    // The game's own FidelityFX DLLs: left alone (Step 2 restores them if overwritten).
                    if (InstallationManifestHelper.IsGameOwnableFfxDll(artifact) && !IsProvablyOurFfxCopy(manifest, gameDir, artifact))
                        continue;

                    var artifactPath = Path.Combine(gameDir, artifact);
                    try
                    {
                        if (File.Exists(artifactPath))
                        {
                            DeleteFileWithRetry(artifactPath);
                            _diagnostics.Log($"[Uninstall] Removed known OptiScaler file not tracked in manifest: {artifact}");
                        }
                    }
                    catch (Exception ex) { _diagnostics.Log($"[Uninstall] Failed to remove known file '{artifact}': {ex.Message}"); }
                }

                // Step 2: Restore overwritten files from backup (external store or legacy folder).
                // If v2 tracking is unavailable, fall back to legacy BackedUpFiles list.
                // A failed restore is recorded: the backup is the only copy of the original file,
                // so it must be kept on disk instead of being deleted as part of "successful" cleanup.
                if (manifest.FilesOverwritten.Count > 0)
                {
                    var overwrittenByPath = new Dictionary<string, ManifestFileRecord>(StringComparer.OrdinalIgnoreCase);
                    foreach (var overwritten in manifest.FilesOverwritten)
                        overwrittenByPath[overwritten.RelativePath] = overwritten;

                    failedRestores.AddRange(RestoreSafety.RestoreAll(overwrittenByPath.Keys, relativePath =>
                    {
                        var overwritten = overwrittenByPath[relativePath];
                        if (_backupStore.RestoreFile(storeKey ?? gameDir, gameDir, relativePath, overwritten.BackupRelativePath))
                            return true;

                        // Fallback: try legacy in-folder backup. Both sides come from the manifest,
                        // so both must stay inside their respective roots.
                        var legacyRelative = overwritten.BackupRelativePath ?? relativePath;
                        if (!SafePath.TryResolveUnderRoot(legacyBackupDir, legacyRelative, out var legacyBackupPath) ||
                            !SafePath.TryResolveUnderRoot(gameDir, relativePath, out var legacyTarget))
                            return false;
                        if (!File.Exists(legacyBackupPath)) return false;
                        File.Copy(legacyBackupPath!, legacyTarget!, overwrite: true);
                        return true;
                    }));
                }
                else
                {
                    failedRestores.AddRange(RestoreSafety.RestoreAll(manifest.BackedUpFiles, relativePath =>
                    {
                        if (_backupStore.RestoreFile(storeKey ?? gameDir, gameDir, relativePath))
                            return true;

                        // Fallback: try legacy in-folder backup
                        if (!SafePath.TryResolveUnderRoot(legacyBackupDir, relativePath, out var legacyBackupPath) ||
                            !SafePath.TryResolveUnderRoot(gameDir, relativePath, out var legacyTarget))
                            return false;
                        if (!File.Exists(legacyBackupPath)) return false;
                        File.Copy(legacyBackupPath!, legacyTarget!, overwrite: true);
                        return true;
                    }));
                }

                // Step 3: Remove installed (now-empty) subdirectories, deepest first
                foreach (var installedDir in InstallationManifestHelper.GetSafeRelativePaths(manifest.InstalledDirectories)
                             .OrderByDescending(d => d.Length))
                {
                    try
                    {
                        var dirPath = Path.Combine(gameDir, installedDir);
                        if (Directory.Exists(dirPath) && !Directory.EnumerateFileSystemEntries(dirPath).Any())
                            DeleteDirectoryWithRetry(dirPath, false);
                    }
                    catch (Exception ex) { _diagnostics.Log($"[Uninstall] Failed to remove directory '{installedDir}': {ex.Message}"); }
                }

                // Step 3b: Unconditionally remove known OptiScaler directories.
                // These may still exist if they contained files not tracked in the manifest
                // (e.g. after an update where the directory already existed pre-install).
                foreach (var knownDir in KnownOptiscalerDirectories)
                {
                    try
                    {
                        foreach (var dirPath in ResolveKnownDirectoriesIgnoreCase(gameDir, knownDir).ToList())
                        {
                            DeleteDirectoryWithRetry(dirPath, true);
                            _diagnostics.Log($"[Uninstall] Removed known OptiScaler directory: {Path.GetFileName(dirPath)}");
                        }
                    }
                    catch (Exception ex) { _diagnostics.Log($"[Uninstall] Failed to remove known directory '{knownDir}': {ex.Message}"); }
                }
            }
            else
            {
                // ── Legacy fallback (no manifest present) ─────────────────────────
                // Covers installations created before the manifest system was introduced.

                // Collect all directories to scan: gameDir + Phoenix subdir if present
                var dirsToScan = new List<string> { gameDir };
                var phoenixDir = DetectCorrectInstallDirectory(gameDir);
                if (!phoenixDir.Equals(gameDir, StringComparison.OrdinalIgnoreCase))
                    dirsToScan.Add(phoenixDir);

                // Restore backed-up files first
                foreach (var dir in dirsToScan)
                {
                    var innerLegacyBackupDir = Path.Combine(dir, BackupFolderName);
                    if (Directory.Exists(innerLegacyBackupDir))
                    {
                        foreach (var backupFile in Directory.GetFiles(innerLegacyBackupDir, "*.*", SearchOption.AllDirectories))
                        {
                            var relativePath = Path.GetRelativePath(innerLegacyBackupDir, backupFile);
                            try
                            {
                                if (relativePath.Equals(ManifestFileName, StringComparison.OrdinalIgnoreCase))
                                    continue;

                                var destPath = Path.Combine(dir, relativePath);
                                File.Copy(backupFile, destPath, overwrite: true);
                            }
                            catch (Exception ex)
                            {
                                failedRestores.Add(relativePath);
                                _diagnostics.Log($"[Uninstall] Failed to restore legacy backup file: {ex.Message}");
                            }
                        }

                        if (!RestoreSafety.CanDeleteBackup(failedRestores))
                            _diagnostics.Log("[Uninstall] Legacy backup folder kept because at least one original file could not be restored.");
                        else
                        {
                            try { DeleteDirectoryWithRetry(innerLegacyBackupDir, true); }
                            catch (Exception ex) { _diagnostics.Log($"[Uninstall] Failed to delete legacy backup dir: {ex.Message}"); }
                        }
                    }
                }

                foreach (var dir in dirsToScan)
                {
                    var innerLegacyBackupDir2 = Path.Combine(dir, BackupFolderName);
                    foreach (var fileName in KnownOptiscalerArtifacts)
                    {
                        var filePath = Path.Combine(dir, fileName);
                        if (!File.Exists(filePath)) continue;

                        // No manifest: can't tell a game's own FidelityFX DLL from ours.
                        if (InstallationManifestHelper.IsGameOwnableFfxDll(fileName)) continue;

                        try
                        {
                            // Always delete OptiScaler config/log
                            if (fileName.StartsWith("OptiScaler", StringComparison.OrdinalIgnoreCase))
                            {
                                DeleteFileWithRetry(filePath);
                                continue;
                            }

                            // For DLLs: only delete if there was no original backup
                            // (backup dir was already deleted above, so !Directory.Exists is true
                            // when there was no backup — safe to delete)
                            var backupPath = Path.Combine(legacyBackupDir, fileName);
                            if (!File.Exists(backupPath) && !Directory.Exists(legacyBackupDir))
                                DeleteFileWithRetry(filePath);
                        }
                        catch (Exception ex) { _diagnostics.Log($"[Uninstall] Failed to clean legacy artifact '{fileName}': {ex.Message}"); }
                    }
                }
            }

            RemovePluginsDirIfEmpty(gameDir);

            // Clean up runtime-generated files that no game would have
            // (these are created when the game runs with OptiScaler, not during install)
            foreach (var runtimeFile in new[] { "OptiScaler.log", "fakenvapi.log", "fakenvapi.ini", "dlss-enabler.log" })
            {
                var runtimePath = Path.Combine(gameDir, runtimeFile);
                try { if (File.Exists(runtimePath)) DeleteFileWithRetry(runtimePath); }
                catch (Exception ex) { _diagnostics.Log($"[Uninstall] Could not delete runtime file '{runtimeFile}': {ex.Message}"); }
            }

            // dlss-enabler-headless.dll itself lives wherever ResolveExtrasRoot put it (see
            // InstallOptiScaler's DLSS Enabler step) — its own runtime log lands next to it there.
            try
            {
                var enablerLogPath = Path.Combine(ResolveExtrasRoot(gameDir), "dlss-enabler.log");
                if (File.Exists(enablerLogPath)) DeleteFileWithRetry(enablerLogPath);
            }
            catch (Exception ex) { _diagnostics.Log($"[Uninstall] Could not delete runtime file 'dlss-enabler.log': {ex.Message}"); }

            // Remove external backup store entry ONLY when every original was restored. A
            // locked/corrupt backup would otherwise be destroyed while the game is left with
            // OptiScaler's DLL in place, making the installation unrecoverable.
            if (RestoreSafety.CanDeleteBackup(failedRestores))
                _backupStore.DeleteBackup(storeKey ?? gameDir);
            else
                _diagnostics.Log($"[Uninstall] Backup store KEPT: {failedRestores.Count} original file(s) could not be restored: {string.Join(", ", failedRestores)}");

            // Remove legacy OptiScalerBackup/ folder if it still exists
            // (first uninstall after migration from v1.0.4, or if migration was skipped)
            if (RestoreSafety.CanDeleteBackup(failedRestores) && Directory.Exists(legacyBackupDir))
            {
                try { DeleteDirectoryWithRetry(legacyBackupDir, true); }
                catch (Exception ex) { _diagnostics.Log($"[Uninstall] Could not remove legacy backup directory: {ex.Message}"); }
            }

            // Clear game state immediately so the UI reflects the uninstallation
            game.IsOptiscalerInstalled = false;
            game.OptiscalerVersion = null;
            game.IsHelixSRInstalled = false;
            game.HelixSRVersion = null;
            game.Fsr4ExtraVersion = null;
            game.IsFsr4DllSwapped = false;
            game.Fsr4DllSwapTargetFileName = null;

            // Re-analyze to refresh DLSS/FSR/XeSS detection after files were removed/restored
            var analyzer = AppServices.Analyzer;
            GameAnalyzerService.InvalidateCacheForPath(game.InstallPath);
            analyzer.AnalyzeGame(game, forceRefresh: true);
            GameAnalyzerService.FlushCacheToDisk();

            // Files that could be native game files were left behind on purpose (we can't tell
            // without a manifest whether the game shipped them) - surface that to the caller
            // instead of silently pretending the folder is fully clean. Exclude anything the
            // manifest tracked as FilesOverwritten/BackedUpFiles — those aren't a mystery, we know
            // exactly what happened to them and Step 2 above already restored them correctly (e.g.
            // a game's own dxgi.dll used as the injection target, or a DLL-swap target that happens
            // to share a name with a SensitiveArtifacts entry — see SwapFsr4Dll).
            var knownRestoredFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (manifest != null)
            {
                foreach (var f in manifest.FilesOverwritten) knownRestoredFiles.Add(f.RelativePath);
                foreach (var f in manifest.BackedUpFiles) knownRestoredFiles.Add(f);
            }
            var remainingSensitive = SensitiveArtifacts
                .Where(f => !knownRestoredFiles.Contains(f) && File.Exists(Path.Combine(gameDir, f)))
                .ToList();

            return new UninstallResult(usedLegacyFallback, remainingSensitive, failedRestores);
        }

        public bool RecoverIncompleteInstallIfNeeded(string installRoot)
        {
            if (string.IsNullOrWhiteSpace(installRoot) || !Directory.Exists(installRoot))
                return false;

            string? manifestPath = null;
            try
            {
                var options = new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    IgnoreInaccessible = true,
                    MatchCasing = MatchCasing.CaseInsensitive
                };

                manifestPath = Directory.GetFiles(installRoot, ManifestFileName, options).FirstOrDefault();
            }
            catch
            {
                return false;
            }

            if (string.IsNullOrEmpty(manifestPath) || !File.Exists(manifestPath))
                return false;

            InstallationManifest? manifest;
            try
            {
                var manifestJson = File.ReadAllText(manifestPath);
                manifest = JsonSerializer.Deserialize(manifestJson, OptimizerContext.Default.InstallationManifest);
            }
            catch
            {
                return false;
            }

            if (manifest == null)
                return false;

            if (string.Equals(manifest.OperationStatus, "committed", StringComparison.OrdinalIgnoreCase))
                return false;

            var gameDir = !string.IsNullOrWhiteSpace(manifest.InstalledGameDirectory) &&
                          Directory.Exists(manifest.InstalledGameDirectory)
                ? manifest.InstalledGameDirectory
                : Path.GetDirectoryName(Path.GetDirectoryName(manifestPath));

            if (string.IsNullOrWhiteSpace(gameDir) || !Directory.Exists(gameDir))
                return false;

            var backupDir = Path.Combine(gameDir, BackupFolderName);
            _diagnostics.Log($"[Recovery] Found incomplete install manifest (status={manifest.OperationStatus}). Starting recovery for: {gameDir}");

            var rollbackSummary = RollbackFailedInstall(gameDir, backupDir, manifest);
            ValidateAndHealPostUninstall(gameDir, backupDir, manifest);

            _diagnostics.Log($"[Recovery] Completed. Restored={rollbackSummary.Restored}, Deleted={rollbackSummary.Deleted}");
            return true;
        }

        private void CleanupPriorInstallForUpdate(string gameDir, string storeKey, InstallationManifest priorManifest, ITransactionJournal rollbackJournal) =>
            _cleaner.CleanupPriorInstallForUpdate(gameDir, storeKey, priorManifest, rollbackJournal);

        private static void RemovePluginsDirIfEmpty(string dir, ITransactionJournal? rollbackJournal = null) =>
            AppServices.CreateResidualCleaner().RemovePluginsDirIfEmpty(dir, rollbackJournal);

        private List<KeyFileSnapshot> CapturePreInstallKeySnapshot(string gameDir, string injectionDllName) =>
            _cleaner.CapturePreInstallKeySnapshot(gameDir, injectionDllName);

        private static string? ComputeSha256(string filePath) => InstallationFileOps.ComputeSha256(filePath);

        private static bool LooksLikeReshadeDll(string path) => InstallationFileOps.LooksLikeReshadeDll(path);

        private static void SaveManifest(string manifestPath, InstallationManifest manifest)
        {
            var manifestJson = JsonSerializer.Serialize(manifest, OptimizerContext.Default.InstallationManifest);
            File.WriteAllText(manifestPath, manifestJson);
        }

        private RollbackResult RollbackFailedInstall(string gameDir, string backupDir, InstallationManifest manifest) =>
            _backups.RollbackFailedInstall(gameDir, backupDir, manifest);

        private void ValidateAndHealPostUninstall(string gameDir, string backupDir, InstallationManifest? manifest)
        {
            var preInstallState = InstallationManifestHelper.BuildPreInstallStateMap(manifest);
            var deletedResidues = 0;
            var restoredFiles = 0;

            // 1) Ensure files created by install are removed.
            if (manifest != null)
            {
                foreach (var record in manifest.FilesCreated)
                {
                    if (!InstallationManifestHelper.IsSafeRelativePath(record.RelativePath))
                        continue;
                    var fullPath = Path.Combine(gameDir, record.RelativePath);
                    if (TryDeleteFileIfExists(fullPath))
                    {
                        deletedResidues++;
                        _diagnostics.Log($"[Uninstall][Validate] Removed residue created by install: {record.RelativePath}");
                    }
                }

                // 2) Ensure overwritten files were restored.
                foreach (var record in manifest.FilesOverwritten)
                {
                    if (!record.ExistedBefore ||
                        !InstallationManifestHelper.IsSafeRelativePath(record.RelativePath))
                        continue;

                    var targetPath = Path.Combine(gameDir, record.RelativePath);
                    var currentHash = File.Exists(targetPath) ? ComputeSha256(targetPath) : null;
                    var hashMismatch = !string.IsNullOrEmpty(record.PreInstallSha256) &&
                                       !string.Equals(record.PreInstallSha256, currentHash, StringComparison.OrdinalIgnoreCase);

                    if (!File.Exists(targetPath) || hashMismatch)
                    {
                        if (TryRestoreFromBackup(gameDir, backupDir, record.RelativePath, record.BackupRelativePath))
                        {
                            restoredFiles++;
                            _diagnostics.Log($"[Uninstall][Validate] Restored overwritten file from backup: {record.RelativePath}");
                        }
                    }
                }
            }

            // 3) Fallback sweep over known artifacts.
            // Only delete if we can confirm OptiScaler created the file (it's in FilesCreated).
            // Never delete files that were backed up/restored (game-native) or files
            // that OptiScaler never touched (not in the manifest at all).
            var backedUpFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (manifest != null)
            {
                foreach (var f in manifest.FilesOverwritten)
                    backedUpFiles.Add(f.RelativePath);
                foreach (var f in manifest.BackedUpFiles)
                    backedUpFiles.Add(f);
            }

            foreach (var relativePath in KnownOptiscalerArtifacts)
            {
                var fullPath = Path.Combine(gameDir, relativePath);
                if (!File.Exists(fullPath))
                    continue;

                // Skip files that were backed up — they belong to the game
                if (backedUpFiles.Contains(relativePath))
                    continue;

                // If we have a pre-install snapshot showing the file existed, try to restore it
                if (preInstallState.TryGetValue(relativePath, out var snapshot) && snapshot.Existed)
                {
                    var currentHash = ComputeSha256(fullPath);
                    var expectedHash = snapshot.Sha256;
                    var mismatch = !string.IsNullOrEmpty(expectedHash) &&
                                   !string.Equals(expectedHash, currentHash, StringComparison.OrdinalIgnoreCase);

                    if (mismatch && TryRestoreFromBackup(gameDir, backupDir, relativePath, relativePath))
                    {
                        restoredFiles++;
                        _diagnostics.Log($"[Uninstall][Validate] Restored key file to pre-install state: {relativePath}");
                    }
                    continue;
                }

                // Only delete if this file was created by OptiScaler (not a game file)
                var wasCreatedByInstall = manifest?.FilesCreated
                    .Any(f => f.RelativePath.Equals(relativePath, StringComparison.OrdinalIgnoreCase)) ?? false;

                if (wasCreatedByInstall)
                {
                    if (TryDeleteFileIfExists(fullPath))
                    {
                        deletedResidues++;
                        _diagnostics.Log($"[Uninstall][Validate] Removed known residue: {relativePath}");
                    }
                }
            }

            // NOTE: Backup directory cleanup is now handled by ForceRemoveAllArtifacts.

            _diagnostics.Log($"[Uninstall][Validate] Validation completed. Restored={restoredFiles}, ResiduesRemoved={deletedResidues}");
        }

        /// <summary>
        /// Public entry point for the "Folder Cleanup" feature.
        /// Unconditionally removes all known OptiScaler artifacts from the game directory,
        /// marks the game as uninstalled, and deletes the external backup store entry.
        /// Intended for recovering from corrupted or orphaned OptiScaler installations.
        /// </summary>
        /// <param name="game">The game to clean up.</param>
        /// <param name="selectedSensitiveFiles">
        /// Subset of <see cref="SensitiveArtifacts"/> the user opted to delete.
        /// Pass null or empty to skip all sensitive files.
        /// </param>
        public void ForceFolderCleanup(Game game, IEnumerable<string>? selectedSensitiveFiles = null)
        {
            string? gameDir = null;

            // Priority 1: manifest's InstalledGameDirectory (most accurate — set during install).
            var storeKey = game.InstallPath;
            var manifest = _backupStore.HasValidBackup(storeKey) ? _backupStore.LoadManifest(storeKey) : null;
            if (manifest?.InstalledGameDirectory != null && Directory.Exists(manifest.InstalledGameDirectory))
                gameDir = manifest.InstalledGameDirectory;

            // Priority 2: parent dir of the game executable (same as InstallOptiScaler step 1).
            if (string.IsNullOrEmpty(gameDir) && !string.IsNullOrEmpty(game.ExecutablePath) && File.Exists(game.ExecutablePath))
                gameDir = Path.GetDirectoryName(game.ExecutablePath);

            // Priority 3: DetermineInstallDirectory — mirrors the exact logic used during install
            // (detects Binaries/Win64, Phoenix subdirs, etc.).  This is the critical fallback that
            // was missing and caused cleanup to target the wrong root directory.
            if (string.IsNullOrEmpty(gameDir))
            {
                var detected = DetermineInstallDirectory(game);
                if (!string.IsNullOrEmpty(detected) && Directory.Exists(detected))
                    gameDir = detected;
            }

            // Priority 4: InstallPath root as last resort.
            if (string.IsNullOrEmpty(gameDir) && !string.IsNullOrEmpty(game.InstallPath) && Directory.Exists(game.InstallPath))
                gameDir = game.InstallPath;

            if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir))
                throw new Exception($"Could not determine game directory for '{game.Name}'.");

            _diagnostics.Log($"[FolderCleanup] Starting force cleanup for '{game.Name}' at: {gameDir}");

            ForceRemoveAllArtifacts(gameDir, manifest, selectedSensitiveFiles);

            // Delete the external backup store so future installs start fresh.
            _backupStore.DeleteBackup(storeKey);

            // Remove legacy OptiScalerBackup/ folder if still present.
            var legacyBackupDir = Path.Combine(gameDir, BackupFolderName);
            if (Directory.Exists(legacyBackupDir))
            {
                try { Directory.Delete(legacyBackupDir, true); }
                catch (Exception ex) { _diagnostics.Log($"[FolderCleanup] Could not remove legacy backup dir: {ex.Message}"); }
            }

            // Mark the game as uninstalled and re-run the analyser so that FSR/XeSS/DLSS
            // badge state is refreshed (e.g. if the user selected sensitive files for deletion
            // those DLLs are now gone and the corresponding badges should disappear).
            // We force IsOptiscalerInstalled = false AFTER AnalyzeGame so that any re-detection
            // of OptiScaler by the analyser (e.g. because dxgi.dll was intentionally kept) does
            // not create a "stuck-as-installed" loop.
            game.IsOptiscalerInstalled = false;
            game.OptiscalerVersion = null;
            game.IsHelixSRInstalled = false;
            game.HelixSRVersion = null;
            game.Fsr4ExtraVersion = null;

            var analyzer = AppServices.Analyzer;
            GameAnalyzerService.InvalidateCacheForPath(game.InstallPath);
            analyzer.AnalyzeGame(game, forceRefresh: true);

            // Override any OptiScaler re-detection from the analyser — files that remain
            // are sensitive ones the user explicitly chose to keep, not a live installation.
            game.IsOptiscalerInstalled = false;
            game.OptiscalerVersion = null;
            game.IsHelixSRInstalled = false;
            game.HelixSRVersion = null;
            game.Fsr4ExtraVersion = null;

            GameAnalyzerService.FlushCacheToDisk();

            _diagnostics.Log($"[FolderCleanup] Completed for '{game.Name}'.");
        }

        /// <summary>
        /// Returns true if the given directory contains files that indicate a leftover or
        /// corrupted OptiScaler installation (i.e. game is "not installed" but artifacts remain).
        /// Used by the UI to prompt a cleanup before a fresh install.
        /// </summary>
        public static bool HasCorruptArtifacts(string gameDir)
        {
            if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir))
                return false;

            // Core OptiScaler files that should never exist unless it was installed.
            var indicators = new[]
            {
                "OptiScaler.ini", "OptiScaler.log", "OptiScaler.dll",
                "setup_linux.sh", "setup_windows.bat",
                "fakenvapi.ini",  "fakenvapi.log",  "fakenvapi.dll",
                "dlssg_to_fsr3_amd_is_better.dll",
            };

            foreach (var file in indicators)
                if (File.Exists(Path.Combine(gameDir, file)))
                    return true;

            // OptiScaler's exclusive subdirectory — either spelling (see AgilitySdkDirectoryName)
            if (ResolveKnownDirectoriesIgnoreCase(gameDir, AgilitySdkDirectoryName).Any())
                return true;

            // OptiPatcher plugin — may be at root or under OptiScaler\, depending on layout
            if (File.Exists(Path.Combine(ResolveExtrasRoot(gameDir), "plugins", "OptiPatcher.asi")))
                return true;

            return false;
        }

        private void ForceRemoveAllArtifacts(string gameDir, InstallationManifest? manifest, IEnumerable<string>? extraFilesToDelete = null)
        {
            var dirsToScan = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { gameDir };
            var phoenixDir = DetectCorrectInstallDirectory(gameDir);
            if (!phoenixDir.Equals(gameDir, StringComparison.OrdinalIgnoreCase))
                dirsToScan.Add(phoenixDir);

            var deletedCount = 0;

            foreach (var dir in dirsToScan)
            {
                // Delete every known artifact file unconditionally — except the game's own FidelityFX
                // DLLs (loader/upscaler/frame generation...), which native-FSR games ship under the
                // exact same names: only removed when the manifest proves the copy is ours. The ones
                // the user may still want gone are opt-in via extraFilesToDelete (SensitiveArtifacts).
                foreach (var artifact in KnownOptiscalerArtifacts)
                {
                    if (InstallationManifestHelper.IsGameOwnableFfxDll(artifact) && !IsProvablyOurFfxCopy(manifest, dir, artifact))
                        continue;

                    var fullPath = Path.Combine(dir, artifact);
                    try
                    {
                        if (File.Exists(fullPath))
                        {
                            File.Delete(fullPath);
                            deletedCount++;
                            _diagnostics.Log($"[Uninstall][ForceClean] Deleted file: {artifact}");
                        }
                    }
                    catch (Exception ex)
                    {
                        _diagnostics.Log($"[Uninstall][ForceClean] Could not delete '{artifact}': {ex.Message}");
                    }
                }

                // Delete every known OptiScaler directory unconditionally (including contents)
                foreach (var knownDir in KnownOptiscalerDirectories)
                {
                    try
                    {
                        foreach (var fullPath in ResolveKnownDirectoriesIgnoreCase(dir, knownDir).ToList())
                        {
                            DeleteDirectoryWithRetry(fullPath, true);
                            _diagnostics.Log($"[Uninstall][ForceClean] Deleted directory: {Path.GetFileName(fullPath)}");
                        }
                    }
                    catch (Exception ex)
                    {
                        _diagnostics.Log($"[Uninstall][ForceClean] Could not delete directory '{knownDir}': {ex.Message}");
                    }
                }

                RemovePluginsDirIfEmpty(dir);

                // Remove legacy OptiScalerBackup directory
                var backupDir = Path.Combine(dir, BackupFolderName);
                try
                {
                    if (Directory.Exists(backupDir))
                    {
                        Directory.Delete(backupDir, true);
                        _diagnostics.Log("[Uninstall][ForceClean] Removed backup directory.");
                    }
                }
                catch (Exception ex)
                {
                    _diagnostics.Log($"[Uninstall][ForceClean] Could not remove backup directory: {ex.Message}");
                }

                // Delete user-selected sensitive files
                if (extraFilesToDelete != null)
                {
                    foreach (var sensitiveFile in InstallationManifestHelper.GetSafeRelativePaths(extraFilesToDelete))
                    {
                        var fullPath = Path.Combine(dir, sensitiveFile);
                        try
                        {
                            if (File.Exists(fullPath))
                            {
                                File.Delete(fullPath);
                                deletedCount++;
                                _diagnostics.Log($"[Uninstall][ForceClean] Deleted sensitive file: {sensitiveFile}");
                            }
                        }
                        catch (Exception ex)
                        {
                            _diagnostics.Log($"[Uninstall][ForceClean] Could not delete sensitive file '{sensitiveFile}': {ex.Message}");
                        }
                    }
                }
            }

            _diagnostics.Log($"[Uninstall][ForceClean] Final sweep completed. Files removed: {deletedCount}");
        }

        /// <summary>
        /// Compares the actual files in the cached OptiScaler version (and component caches)
        /// against what remains in the game directory. Any file whose name matches a cached
        /// file is deleted unconditionally. This catches files not in KnownOptiscalerArtifacts
        /// (e.g. new DLLs added in future OptiScaler versions, setup scripts, readme files,
        /// subdirectories like D3D12_Optiscaler/, Licenses/, etc.).
        /// </summary>
        private void SweepResidualFilesFromCache(string gameDir, InstallationManifest? manifest)
        {
            var componentService = AppServices.Components;
            var cacheDirs = new List<string>();

            // Resolve the OptiScaler version cache directory
            var version = manifest?.OptiscalerVersion;
            if (!string.IsNullOrEmpty(version))
            {
                var optiCachePath = componentService.GetOptiScalerCachePath(version);
                if (Directory.Exists(optiCachePath))
                    cacheDirs.Add(optiCachePath);
            }

            // Also check Fakenvapi, NukemFG, Extras and OptiPatcher caches
            var fakenvapiCache = componentService.GetFakenvapiCachePath();
            if (Directory.Exists(fakenvapiCache))
                cacheDirs.Add(fakenvapiCache);

            var nukemCache = componentService.GetNukemFGCachePath();
            if (Directory.Exists(nukemCache))
                cacheDirs.Add(nukemCache);

            if (cacheDirs.Count == 0)
            {
                _diagnostics.Log("[Uninstall][CacheSweep] No cache directories found — skipping cache-based sweep.");
                return;
            }

            // Build the set of relative paths from all cache directories
            var cachedRelativePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var cacheDir in cacheDirs)
            {
                try
                {
                    foreach (var entry in Directory.GetFileSystemEntries(cacheDir, "*", SearchOption.AllDirectories))
                    {
                        var relativePath = Path.GetRelativePath(cacheDir, entry);
                        cachedRelativePaths.Add(relativePath);
                    }
                }
                catch (Exception ex)
                {
                    _diagnostics.Log($"[Uninstall][CacheSweep] Error enumerating cache dir '{cacheDir}': {ex.Message}");
                }
            }

            if (cachedRelativePaths.Count == 0)
            {
                _diagnostics.Log("[Uninstall][CacheSweep] Cache directories are empty — skipping.");
                return;
            }

            // Collect all game directories to scan (main + Phoenix/UE5 subdirs)
            var dirsToScan = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { gameDir };
            var phoenixDir = DetectCorrectInstallDirectory(gameDir);
            if (!phoenixDir.Equals(gameDir, StringComparison.OrdinalIgnoreCase))
                dirsToScan.Add(phoenixDir);

            var deletedCount = 0;

            foreach (var dir in dirsToScan)
            {
                foreach (var relativePath in cachedRelativePaths)
                {
                    var fullPath = Path.Combine(dir, relativePath);

                    // Delete files
                    try
                    {
                        if (File.Exists(fullPath))
                        {
                            File.Delete(fullPath);
                            deletedCount++;
                            _diagnostics.Log($"[Uninstall][CacheSweep] Deleted residual file: {relativePath}");
                        }
                    }
                    catch (Exception ex)
                    {
                        _diagnostics.Log($"[Uninstall][CacheSweep] Could not delete '{relativePath}': {ex.Message}");
                    }
                }

                // Delete directories that came from the cache (deepest first)
                var cachedDirs = cachedRelativePaths
                    .Select(p => Path.Combine(dir, p))
                    .Where(p => Directory.Exists(p))
                    .OrderByDescending(p => p.Length);

                foreach (var dirPath in cachedDirs)
                {
                    try
                    {
                        if (Directory.Exists(dirPath) && !Directory.EnumerateFileSystemEntries(dirPath).Any())
                        {
                            Directory.Delete(dirPath, false);
                            _diagnostics.Log($"[Uninstall][CacheSweep] Removed empty directory: {Path.GetRelativePath(dir, dirPath)}");
                        }
                    }
                    catch (Exception ex)
                    {
                        _diagnostics.Log($"[Uninstall][CacheSweep] Could not remove directory: {ex.Message}");
                    }
                }
            }

            _diagnostics.Log($"[Uninstall][CacheSweep] Cache comparison sweep completed. Residual files removed: {deletedCount}");
        }

        /// <summary>Compatibility alias retained for the uninstall/HelixSR call sites; the real
        /// transaction journal is now a collaborator shared with the install orchestrator.</summary>
        private sealed class InstallationRollbackJournal : TransactionJournal
        {
            public InstallationRollbackJournal(string gameDir) : base(gameDir) { }
        }

        private static bool TryRestoreFromBackup(string gameDir, string backupDir, string relativePath, string? backupRelativePath) =>
            InstallationFileOps.TryRestoreFromBackup(gameDir, backupDir, relativePath, backupRelativePath);

        private static bool TryDeleteFileIfExists(string fullPath) => InstallationFileOps.TryDeleteFileIfExists(fullPath);

        /// <summary>
        /// Determines the correct installation directory for games based on user rules.
        /// </summary>
        /// <summary>
        /// Checks whether an executable sits directly under a "Binaries/Win64" folder (Unreal Engine's
        /// shipping layout), independent of the OS path separator. Directory.GetFiles returns '\' on
        /// Windows and '/' on Linux, so a literal @"Binaries\Win64" substring check never matches on
        /// Linux/SteamOS — comparing folder names instead keeps this working on both.
        /// </summary>
        private static bool IsUnderBinariesWin64(string exePath) => GameLayoutResolver.IsUnderBinariesWin64(exePath);

        public string? DetermineInstallDirectory(Game game) => _layout.DetermineInstallDirectory(game);

        public string? DetermineMainExecutable(Game game) => _layout.DetermineMainExecutable(game);

        private string DetectCorrectInstallDirectory(string baseDir) =>
            GameLayoutResolver.DetectCorrectInstallDirectory(baseDir);

        /// <summary>
        /// Forces OptiScaler to use the FSR 4 Swap software fallback on GPUs that lack native FP8 hardware.
        /// RDNA4 (Radeon RX 9000) gets FSR4 automatically with the default Fsr4ForceModel=0 (no override),
        /// but every other GPU needs Fsr4ForceModel=2 set explicitly — otherwise OptiScaler silently falls
        /// back to FSR3 and the injected FSR 4 Swap DLL never activates (it won't even show up in-game).
        /// UpscalerIndex must also be forced to 0: on "auto" it only resolves to the FSR4 backend for
        /// RDNA4, and to FSR3 for everything else, so without it Fsr4ForceModel never even gets a FSR4
        /// backend to apply to.
        /// AMD's own amdxcffx64.dll (the official 4.1.1+ driver build) additionally does its own internal
        /// GPU validation and only whitelists RDNA4/RDNA3-desktop for INT8 — Fsr4ForceModel alone isn't
        /// enough on everything else (RDNA3 mobile/APU, RDNA2, Intel, Nvidia), so Fsr4ForceEnableInt8=true
        /// and Fsr4Update=true (updates FSR3.X to FSR4, only defaults to true on RDNA4) are also needed.
        ///
        /// LoadCustomAmdxc64OnRdna2 tells OptiScaler to load a custom amdxc64.dll from OptiDllPath
        /// (".\OptiScaler\amdxc64.dll" by default). Most Extras releases don't bundle that file — it
        /// isn't produced by the FSR 4 Swap build process, it has to be sourced separately (historically,
        /// hand-extracted from an old AMD Adrenalin driver package). Setting this key with no file behind
        /// it makes OptiScaler try to load a DLL that doesn't exist, which was suspected as a cause of
        /// games failing to launch after installing FSR 4 Swap on RDNA2 (2026-08-17) — so this only gets
        /// set when that file has actually been placed there (see the copy step in the call sites, which
        /// pulls it from ComponentManagementService.GetCachedCustomAmdxc64Path if the downloaded Extras
        /// archive included one). No file there → key stays unset, same as before.
        /// </summary>
        /// <summary>
        /// Copies a downloaded RDNA2 amdxc64.dll companion into OptiDllPath (ResolveExtrasRoot) so
        /// ConfigureFsr4IntFallback can find it and enable LoadCustomAmdxc64OnRdna2.
        /// </summary>
        public void InstallCustomAmdxc64(string gameDir, string sourcePath)
        {
            var extrasRoot = ResolveExtrasRoot(gameDir);
            Directory.CreateDirectory(extrasRoot);
            File.Copy(sourcePath, Path.Combine(extrasRoot, Fsr4Int8DllHelper.CustomRdna2FileName), overwrite: true);
        }

        public void InstallAsiPlugin(string gameDir, string asiSourcePath)
        {
            var pluginsDir = Path.Combine(ResolveExtrasRoot(gameDir), "plugins");
            Directory.CreateDirectory(pluginsDir);
            var asiFileName = Path.GetFileName(asiSourcePath);
            var destAsi = Path.Combine(pluginsDir, asiFileName);
            File.Copy(asiSourcePath, destAsi, overwrite: true);
            _diagnostics.Log($"[AsiPlugin] Installed to {destAsi}");

            // LoadAsiPlugins must live in [Plugins] to be honored by OptiScaler's ini schema.
            if (File.Exists(ResolveOptiScalerIniPath(gameDir)))
            {
                ModifyOptiScalerIni(gameDir, "LoadAsiPlugins", "true", "Plugins");
                _diagnostics.Log($"[AsiPlugin] Patched OptiScaler.ini: [Plugins] LoadAsiPlugins=true ({asiFileName})");
            }
            else
            {
                _diagnostics.Log($"[AsiPlugin] OptiScaler.ini not found at {ResolveOptiScalerIniPath(gameDir)}, skipping patch");
            }
        }

        public void ConfigureFsr4IntFallback(string gameDir, bool isRdna4, bool isRdna2) =>
            InstallationComponentSettings.ConfigureFsr4IntFallback(_ini, _layout, gameDir, isRdna4, isRdna2);

        /// <summary>
        /// Where add-on installs (Streamline, DLSS Enabler, OptiPatcher, FSR4 swap, ...) should write.
        /// Nightly builds ship their own "OptiScaler\" subfolder for everything but the main DLL/ini;
        /// stable/beta/custom builds may or may not. No version/channel check on purpose — this just
        /// asks disk which layout the currently-installed package actually used, so it keeps working
        /// for any custom import too.
        /// </summary>
        public static string ResolveExtrasRoot(string gameDir) => GameLayoutResolver.ResolveExtrasRoot(gameDir);

        public static string ResolveOptiScalerIniPath(string gameDir) =>
            GameLayoutResolver.ResolveOptiScalerIniPath(gameDir);

        private void ModifyOptiScalerIni(string gameDir, string key, string value, string section = "General") =>
            _ini.Modify(gameDir, key, value, section);

        // ── OptiScaler.ini verification ───────────────────────────────────────────
        // The policy's store is process-wide: external services record values they write
        // outside an install, and VerifyIniSettings must see them in this session.
        public static void RecordExternalIniValues(string gameDir, IEnumerable<(string Section, string Key, string Value)> values) =>
            IniVerificationPolicy.Shared.RecordExternal(gameDir, values);

        /// <summary>One line per mismatch ("[Section] Key: expected X, found Y"); empty = all good,
        /// or nothing was recorded this session.</summary>
        public List<string> VerifyIniSettings(string gameDir) => _ini.Verify(gameDir);

        /// <summary>Rewrites every recorded value VerifyIniSettings flags, then re-verifies.</summary>
        public List<string> ReapplyIniSettings(string gameDir) => _ini.Reapply(gameDir);

        public string InstallHelixSR(Game game, string cachePath, string injectionDllName = "dxgi.dll",
                                    string? helixsrVersion = null,
                                    string? overrideGameDir = null)
        {
            _diagnostics.Log($"[Install][HelixSR] Starting HelixSR installation for game: {game.Name}");
            if (!Directory.Exists(cachePath))
                throw new DirectoryNotFoundException("HelixSR cache directory not found. Please download HelixSR first.");

            var cacheFiles = Directory.GetFiles(cachePath, "*.*", SearchOption.AllDirectories);
            if (cacheFiles.Length == 0)
                throw new Exception("HelixSR cache directory is empty. Download again.");

            string? gameDir;
            if (overrideGameDir != null)
                gameDir = overrideGameDir;
            else
            {
                gameDir = DetermineInstallDirectory(game);
                if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir))
                    throw new Exception("Could not automatically detect the game directory. Please use Manual Install.");
            }

            if (string.IsNullOrEmpty(gameDir) || !Directory.Exists(gameDir))
                throw new Exception("Installation cancelled or valid directory not found.");

            // Same guard as InstallOptiScaler: a dlssg_for_sm86 proxy owns its own backup record.
            var dlssgProxyNames = DlssgSm86Records.GetInstalledProxyNames(game, gameDir);
            if (dlssgProxyNames.Contains(injectionDllName, StringComparer.OrdinalIgnoreCase))
                throw new DlssgSm86ProxyCollisionException(injectionDllName, dlssgProxyNames);

            var storeKey = game.InstallPath;
            using var rollbackJournal = new InstallationRollbackJournal(gameDir);
            var priorManifest = _backupStore.LoadManifest(storeKey);
            if (priorManifest != null && !string.Equals(priorManifest.OperationStatus, "committed", StringComparison.OrdinalIgnoreCase))
                priorManifest = null; // only trust committed manifests

            var manifest = new InstallationManifest
            {
                OperationId = Guid.NewGuid().ToString("N"),
                OperationStatus = "in_progress",
                StartedAtUtc = DateTime.UtcNow.ToString("O"),
                OptiscalerVersion = helixsrVersion,
                InjectionMethod = injectionDllName,
                InstallDate = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                InstalledGameDirectory = gameDir,
                IncludesOptiscaler = true,
                IncludesHelixSR = true,
                HelixSRVersion = helixsrVersion
            };
            manifest.ExpectedFinalMarkers.Add(injectionDllName);
            if (priorManifest != null)
            {
                foreach (var dir in priorManifest.InstalledDirectories)
                    if (!manifest.InstalledDirectories.Contains(dir))
                        manifest.InstalledDirectories.Add(dir);
            }
            _backupStore.SaveManifest(storeKey, manifest);

            try
            {
                // Update semantics identical to InstallOptiScaler: restore/remove the previous install
                // inside this transaction, so its original-file backups are carried over, not orphaned.
                if (priorManifest != null)
                    CleanupPriorInstallForUpdate(gameDir, storeKey, priorManifest, rollbackJournal);

                // Destination (relative to gameDir) -> source. Each destination is installed exactly
                // once: the HelixSR/ and HLX-FSR4/ lookups can overlap the package root, and a second
                // copy would back up our own file as if it were a game original.
                var plan = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                void AddTree(string root, string destPrefix)
                {
                    foreach (var src in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                    {
                        var rel = Path.GetRelativePath(root, src);
                        if (IsHelixSRNonPayloadFile(rel)) continue;
                        var destRel = destPrefix.Length == 0 ? rel : Path.Combine(destPrefix, rel);
                        // OptiScaler.dll goes in under the chosen proxy name, as in InstallOptiScaler.
                        if (destRel.Equals("OptiScaler.dll", StringComparison.OrdinalIgnoreCase))
                            plan[injectionDllName] = src;
                        else
                            plan.TryAdd(destRel, src);
                    }
                }

                string sourceRoot = cachePath;
                var scalerDir = Directory.GetDirectories(cachePath, "helixsr-scaler", SearchOption.AllDirectories).FirstOrDefault();
                if (scalerDir != null) sourceRoot = scalerDir;
                else { var subdirs = Directory.GetDirectories(cachePath); if (subdirs.Length == 1) sourceRoot = subdirs[0]; }
                AddTree(sourceRoot, "");

                // HelixSR/ (helixsr.dll + helixsr.ini, required by HLX DLSS). The ZIP's HLX-FSR4/ folder is
                // not copied: it is an FSR 3.1 drop-in meant to replace the game's own FSR DLL, and HelixSR
                // Scaler already carries HLX FSR 4 in OptiScaler/custom/.
                var helixSrDir = Directory.GetDirectories(cachePath, "HelixSR", SearchOption.AllDirectories).FirstOrDefault();
                if (helixSrDir != null) AddTree(helixSrDir, "HelixSR");

                if (!plan.ContainsKey(injectionDllName))
                    throw new Exception("HelixSR package does not contain OptiScaler.dll. Delete it from the cache and download again.");

                // Empty on purpose, same as InstallOptiScaler: CleanupPriorInstallForUpdate already
                // restored/removed the previous install, so anything still on disk is a game original.
                var noPriorFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var (destRel, src) in plan)
                {
                    var destPath = Path.Combine(gameDir, destRel);
                    var destDir = Path.GetDirectoryName(destPath);
                    if (destDir != null && !Directory.Exists(destDir))
                    {
                        rollbackJournal.CaptureDirectoryChain(destDir);
                        Directory.CreateDirectory(destDir);
                        var relDir = Path.GetRelativePath(gameDir, destDir);
                        if (!manifest.InstalledDirectories.Contains(relDir))
                            manifest.InstalledDirectories.Add(relDir);
                    }

                    InstallFileWithBackupTracking(
                        manifest, storeKey, gameDir, src, destPath, destRel,
                        rollbackJournal, noPriorFiles, noPriorFiles);
                }

                manifest.OperationStatus = "committed";
                manifest.FinishedAtUtc = DateTime.UtcNow.ToString("O");
                _backupStore.SaveManifest(storeKey, manifest);

                game.IsOptiscalerInstalled = true;
                game.OptiscalerVersion = helixsrVersion ?? "HelixSR";
                game.IsHelixSRInstalled = true;
                game.HelixSRVersion = helixsrVersion;

                // Post-Install: Re-analyze to refresh component information.
                var analyzer = AppServices.Analyzer;
                GameAnalyzerService.InvalidateCacheForPath(game.InstallPath);
                analyzer.AnalyzeGame(game, forceRefresh: true);
                GameAnalyzerService.FlushCacheToDisk();

                _diagnostics.Log($"[Install][HelixSR] Installation completed: {plan.Count} file(s), {manifest.FilesOverwritten.Count} original(s) backed up");
                return gameDir;
            }
            catch (Exception ex)
            {
                _diagnostics.Log($"[Install][HelixSR] Installation failed. Starting rollback. Error: {ex.Message}");

                manifest.OperationStatus = "failed";
                manifest.FinishedAtUtc = DateTime.UtcNow.ToString("O");
                _backupStore.SaveManifest(storeKey, manifest);

                var rollbackSummary = RollbackFailedInstall(gameDir, _backupStore.GetFilesDir(storeKey), manifest);
                var journalSummary = rollbackJournal.Rollback();
                _diagnostics.Log($"[Install][HelixSR] Rollback completed. Restored={rollbackSummary.Restored}, Deleted={rollbackSummary.Deleted}, Failed={rollbackSummary.FailedPaths.Count}");
                _diagnostics.Log($"[Install][HelixSR] Transaction rollback completed. Restored={journalSummary.Restored}, Deleted={journalSummary.Deleted}, DirectoriesRemoved={journalSummary.DirectoriesRemoved}, Failed={journalSummary.FailedPaths.Count}");

                // Same as InstallOptiScaler: an update must leave the previous install usable.
                // For a new install the backup is only disposable when every restore succeeded.
                if (priorManifest != null)
                {
                    _backupStore.SaveManifest(storeKey, priorManifest);
                }
                else if (RestoreSafety.CanDeleteBackup(rollbackSummary.FailedPaths) &&
                         RestoreSafety.CanDeleteBackup(journalSummary.FailedPaths))
                {
                    _backupStore.DeleteBackup(storeKey);
                }
                else
                {
                    _diagnostics.Log($"[Install][HelixSR] Backup store KEPT after failed rollback: {string.Join(", ", rollbackSummary.FailedPaths.Concat(journalSummary.FailedPaths))}");
                }

                throw;
            }
        }

        private static bool IsHelixSRNonPayloadFile(string relativePath) =>
            relativePath.Contains("setup", StringComparison.OrdinalIgnoreCase) ||
            relativePath.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) ||
            relativePath.EndsWith(".ps1", StringComparison.OrdinalIgnoreCase) ||
            relativePath.EndsWith(".sh", StringComparison.OrdinalIgnoreCase) ||
            relativePath.Contains("README", StringComparison.OrdinalIgnoreCase) ||
            relativePath.Contains("LICENSE", StringComparison.OrdinalIgnoreCase) ||
            relativePath.Contains("THIRD_PARTY", StringComparison.OrdinalIgnoreCase);

    }
}
