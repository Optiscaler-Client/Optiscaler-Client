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
using System.Text.Json.Serialization;

namespace OptiscalerClient.Models
{
    /// <summary>
    /// Controls how the scanner handles games that have no detectable upscaler DLLs.
    /// </summary>
    public enum UpscalerFilterMode
    {
        /// <summary>Scan and show all games normally.</summary>
        ShowAll = 0,
        /// <summary>Scan all games, but automatically hide those without detectable upscalers.
        /// Hidden games remain in the list and can be un-hidden from Organize mode.</summary>
        HideWithoutUpscaler = 1,
        /// <summary>Do not add games that have no detectable DLSS / FSR / XeSS DLLs to the list.
        /// Warning: some games expose their upscaler DLLs outside the standard detection path
        /// and will not appear even if they do support upscaling.</summary>
        SkipWithoutUpscaler = 2,
    }

    /// <summary>
    /// Network and proxy configuration.
    /// </summary>
    public class NetworkConfig
    {
        /// <summary>When true (default), the OS proxy / HTTP_PROXY env vars are used. When false, the explicit settings below apply.</summary>
        public bool UseSystemProxy { get; set; } = true;
        /// <summary>Proxy protocol: "HTTPS" (HTTP CONNECT tunneling) or "SOCKS5".</summary>
        public string ProxyType { get; set; } = "HTTPS";
        /// <summary>Proxy server hostname or IP address.</summary>
        public string? ProxyHost { get; set; } = null;
        /// <summary>Proxy server port number.</summary>
        public int? ProxyPort { get; set; } = null;
        /// <summary>Whether the proxy requires authentication credentials.</summary>
        public bool ProxyRequiresAuth { get; set; } = false;
        /// <summary>Username for authenticated proxies.</summary>
        public string? ProxyUsername { get; set; } = null;
        /// <summary>Password for authenticated proxies. Stored in plaintext; use OS keyring in a future iteration.</summary>
        public string? ProxyPassword { get; set; } = null;
    }

    /// <summary>
    /// Configuration for GitHub repositories
    /// </summary>
    public class RepositoryConfig
    {
        public string RepoOwner { get; set; } = string.Empty;
        public string RepoName { get; set; } = string.Empty;
    }

    /// <summary>
    /// Configuration for scan sources
    /// </summary>
    public class ScanSourcesConfig
    {
        public bool ScanSteam { get; set; } = true;
        public bool ScanHeroic { get; set; } = true;
        public bool ScanEpic { get; set; } = true;
        public bool ScanGOG { get; set; } = true;
        public bool ScanXbox { get; set; } = true;
        public bool ScanEA { get; set; } = true;
        public bool ScanUbisoft { get; set; } = true;
        public bool ScanLutris { get; set; } = true;
        /// <summary>Battle.net has no install manifest we can enumerate cheaply, so its registry
        /// scan stays enabled by default — matching the unconditional scan this setting replaces.
        /// GameScannerService is the consumer; the flag only gates its Battle.net task.</summary>
        public bool ScanBattleNet { get; set; } = true;
        public List<string> CustomFolders { get; set; } = new();
        public UpscalerFilterMode UpscalerFilter { get; set; } = UpscalerFilterMode.ShowAll;
    }

    /// <summary>
    /// GitHub repository endpoints owned by the installed client. Overlaid from the shipped
    /// config.json template on every start; never rewritten from user preferences.
    /// </summary>
    public sealed class RepositorySettings
    {
        public RepositoryConfig App { get; set; } = new();
        public RepositoryConfig OptiScaler { get; set; } = new();
        public RepositoryConfig OptiScalerBetas { get; set; } = new();
        public RepositoryConfig OptiScalerNightly { get; set; } = new();
        public RepositoryConfig Streamline { get; set; } = new();
        public RepositoryConfig OptiScalerExtras { get; set; } = new();
        public RepositoryConfig OptiScalerExtrasFp8 { get; set; } = new();
        public RepositoryConfig Fakenvapi { get; set; } = new();
        public RepositoryConfig HelixSR { get; set; } = new();
        public RepositoryConfig NukemFG { get; set; } = new();
        public RepositoryConfig OptiPatcher { get; set; } = new();
        public RepositoryConfig XeFGUnlock { get; set; } = new();
        public RepositoryConfig DlssEnablerMirror { get; set; } = new();
    }

    /// <summary>
    /// User preferences that are not tied to a window or a live game-list filter.
    /// </summary>
    public sealed class UiPreferences
    {
        public string Language { get; set; } = "en";
        public bool Debug { get; set; } = false;
        public string DefaultProfileName { get; set; } = OptiScalerProfile.BuiltInDefaultName;
        public bool AnimationsEnabled { get; set; } = true;
        public bool PreferGridView { get; set; } = true;
        public bool ShowExperimentalFeatures { get; set; } = false;
        public string RenderingModePreference { get; set; } = "hardware";
        public bool ForcedSoftwareRenderingActive { get; set; } = false;
        public bool NotifiedAboutSoftwareRendering { get; set; } = false;
        public int UncleanShutdownStreak { get; set; } = 0;
        public bool RunInProgress { get; set; } = false;
        public int RenderFpsLimit { get; set; } = 60;
    }

    /// <summary>
    /// Pre-selected versions/options for component installs and version pickers.
    /// </summary>
    public sealed class ComponentDefaults
    {
        public string? DefaultExtrasVersion { get; set; } = null;
        public Fsr4DllVariant? DefaultExtrasVariant { get; set; } = null;
        public string? DefaultOptiScalerVersion { get; set; } = null;
        public bool AutoLatestOptiScalerDefault { get; set; } = true;
        public string DefaultOptiScalerChannel { get; set; } = "stable";
        public string? DefaultOptiPatcherVersion { get; set; } = null;
        public string? DefaultFakenvapiVersion { get; set; } = null;
        public string? DefaultHelixSRVersion { get; set; } = null;
        public string? DefaultNukemFGVersion { get; set; } = null;
        public string? DefaultRenodxVersion { get; set; } = null;
        public string? DefaultInjectionMethod { get; set; } = null;
        public string? DefaultDxgiSpoofing { get; set; } = null;
        public string DefaultDlssNrOnAmdMode { get; set; } = "none";
        public string? DefaultDlssNrOnAmdDanielVersion { get; set; } = null;
        public string? DefaultDlssNrOnAmdWrapperVersion { get; set; } = null;
        public string? DefaultAmdNrBridgeVersion { get; set; } = null;
        public UpscalingQualityPreset? DefaultUpscalingQualityPreset { get; set; } = null;
        public double? DefaultUpscalingCustomRatio { get; set; } = null;
        public OutputUpscalerBackend? DefaultOutputUpscalerBackend { get; set; } = null;
        public GameFrameGenerationSettings? DefaultFrameGenerationSettings { get; set; } = null;
        public bool Fsr4SwapAskEveryTime { get; set; } = true;
        public List<string> Fsr4SwapDefaultFileKeys { get; set; } = new();
        public List<string> CustomOptiScalerVersions { get; set; } = new();
        public List<string> CustomExtrasVersions { get; set; } = new();
        public Dictionary<string, Fsr4DllVariant> CustomExtrasVariants { get; set; } = new();
    }

    /// <summary>
    /// Scanner sources, API keys and the persisted scan exclusion list.
    /// </summary>
    public sealed class ScanSettings
    {
        public ScanSourcesConfig ScanSources { get; set; } = new();
        public string SteamGridDBApiKey { get; set; } = string.Empty;
        public string LastCoverSearchApiKey { get; set; } = string.Empty;
        public List<ScanExclusion> ScanExclusions { get; set; } = new();
    }

    /// <summary>Proxy settings container; <see cref="NetworkConfig"/> stays the wire type.</summary>
    public sealed class NetworkSettings
    {
        public NetworkConfig Values { get; set; } = new();
    }

    /// <summary>
    /// Startup migration/update notification stamps. These are bookkeeping, not preferences.
    /// </summary>
    public sealed class MigrationState
    {
        public string? LastMigratedAppVersion { get; set; } = null;
        public string? LastSeenAppVersion { get; set; } = null;
        public bool HasSeenQuickTour { get; set; } = false;
        public DateTime? LastApiCheckTime { get; set; } = null;
        public DateTime? LastCompatListCheckTime { get; set; } = null;
        public DateTime? LastRenodxModsCheckTime { get; set; } = null;
        public string? LastNotifiedUpdateVersion { get; set; } = null;
        public bool UpdateNotificationDismissed { get; set; } = true;
    }

    /// <summary>
    /// Root configuration. The data lives in composed settings objects; the flat properties
    /// below are JSON-compatibility forwarders so every existing config.json key, every
    /// source-generated type-info entry and every existing consumer keeps working unchanged.
    /// </summary>
    public class AppConfiguration
    {
        [JsonIgnore] public RepositorySettings Repositories { get; set; } = new();
        [JsonIgnore] public UiPreferences Preferences { get; set; } = new();
        [JsonIgnore] public ComponentDefaults Defaults { get; set; } = new();
        [JsonIgnore] public ScanSettings Scanning { get; set; } = new();
        [JsonIgnore] public NetworkSettings Connections { get; set; } = new();
        [JsonIgnore] public MigrationState Migration { get; set; } = new();
        [JsonIgnore] public UiState UiState { get; set; } = new();

        // ── Repository endpoints ───────────────────────────────────────────────
        public RepositoryConfig App { get => Repositories.App; set => Repositories.App = value; }
        public RepositoryConfig OptiScaler { get => Repositories.OptiScaler; set => Repositories.OptiScaler = value; }
        public RepositoryConfig OptiScalerBetas { get => Repositories.OptiScalerBetas; set => Repositories.OptiScalerBetas = value; }
        public RepositoryConfig OptiScalerNightly { get => Repositories.OptiScalerNightly; set => Repositories.OptiScalerNightly = value; }
        public RepositoryConfig Streamline { get => Repositories.Streamline; set => Repositories.Streamline = value; }
        public RepositoryConfig OptiScalerExtras { get => Repositories.OptiScalerExtras; set => Repositories.OptiScalerExtras = value; }
        public RepositoryConfig OptiScalerExtrasFp8 { get => Repositories.OptiScalerExtrasFp8; set => Repositories.OptiScalerExtrasFp8 = value; }
        public RepositoryConfig Fakenvapi { get => Repositories.Fakenvapi; set => Repositories.Fakenvapi = value; }
        public RepositoryConfig HelixSR { get => Repositories.HelixSR; set => Repositories.HelixSR = value; }
        public RepositoryConfig NukemFG { get => Repositories.NukemFG; set => Repositories.NukemFG = value; }
        public RepositoryConfig OptiPatcher { get => Repositories.OptiPatcher; set => Repositories.OptiPatcher = value; }
        public RepositoryConfig XeFGUnlock { get => Repositories.XeFGUnlock; set => Repositories.XeFGUnlock = value; }
        public RepositoryConfig DlssEnablerMirror { get => Repositories.DlssEnablerMirror; set => Repositories.DlssEnablerMirror = value; }

        // ── UI preferences ────────────────────────────────────────────────────
        public string Language { get => Preferences.Language; set => Preferences.Language = value; }
        public bool Debug { get => Preferences.Debug; set => Preferences.Debug = value; }
        public string DefaultProfileName { get => Preferences.DefaultProfileName; set => Preferences.DefaultProfileName = value; }
        public bool AnimationsEnabled { get => Preferences.AnimationsEnabled; set => Preferences.AnimationsEnabled = value; }
        public bool PreferGridView { get => Preferences.PreferGridView; set => Preferences.PreferGridView = value; }
        public bool ShowExperimentalFeatures { get => Preferences.ShowExperimentalFeatures; set => Preferences.ShowExperimentalFeatures = value; }
        public string RenderingModePreference { get => Preferences.RenderingModePreference; set => Preferences.RenderingModePreference = value; }
        public bool ForcedSoftwareRenderingActive { get => Preferences.ForcedSoftwareRenderingActive; set => Preferences.ForcedSoftwareRenderingActive = value; }
        public bool NotifiedAboutSoftwareRendering { get => Preferences.NotifiedAboutSoftwareRendering; set => Preferences.NotifiedAboutSoftwareRendering = value; }
        public int UncleanShutdownStreak { get => Preferences.UncleanShutdownStreak; set => Preferences.UncleanShutdownStreak = value; }
        public bool RunInProgress { get => Preferences.RunInProgress; set => Preferences.RunInProgress = value; }
        public int RenderFpsLimit { get => Preferences.RenderFpsLimit; set => Preferences.RenderFpsLimit = value; }

        // ── Live UI state (separate UiState DTO, mirrored here for compatibility) ──
        public bool HideGamesWithoutUpscaler { get => UiState.HideGamesWithoutUpscaler; set => UiState.HideGamesWithoutUpscaler = value; }
        public bool ShowOnlyInstalled { get => UiState.ShowOnlyInstalled; set => UiState.ShowOnlyInstalled = value; }
        public bool ShowOnlyFavorites { get => UiState.ShowOnlyFavorites; set => UiState.ShowOnlyFavorites = value; }
        public string? DefaultGpuId { get => UiState.DefaultGpuId; set => UiState.DefaultGpuId = value; }
        public bool HasShownInitialScanPrompt { get => UiState.HasShownInitialScanPrompt; set => UiState.HasShownInitialScanPrompt = value; }
        public bool HasCompletedInitialScan { get => UiState.HasCompletedInitialScan; set => UiState.HasCompletedInitialScan = value; }
        public List<string> ScanDriveRoots { get => UiState.ScanDriveRoots; set => UiState.ScanDriveRoots = value; }
        public double WindowWidth { get => UiState.WindowWidth; set => UiState.WindowWidth = value; }
        public double WindowHeight { get => UiState.WindowHeight; set => UiState.WindowHeight = value; }
        public bool WindowMaximized { get => UiState.WindowMaximized; set => UiState.WindowMaximized = value; }
        public double WindowLeft { get => UiState.WindowLeft; set => UiState.WindowLeft = value; }
        public double WindowTop { get => UiState.WindowTop; set => UiState.WindowTop = value; }

        // ── Component defaults ────────────────────────────────────────────────
        /// <summary>The default FSR 4 DLL version to pre-select in ManageGameWindow. Null/"none" means "do not inject".</summary>
        public string? DefaultExtrasVersion { get => Defaults.DefaultExtrasVersion; set => Defaults.DefaultExtrasVersion = value; }
        /// <summary>Variant tab a "Latest version available" FSR 4 default was saved from.</summary>
        public Fsr4DllVariant? DefaultExtrasVariant { get => Defaults.DefaultExtrasVariant; set => Defaults.DefaultExtrasVariant = value; }
        public string? DefaultOptiScalerVersion { get => Defaults.DefaultOptiScalerVersion; set => Defaults.DefaultOptiScalerVersion = value; }
        public bool AutoLatestOptiScalerDefault { get => Defaults.AutoLatestOptiScalerDefault; set => Defaults.AutoLatestOptiScalerDefault = value; }
        public string DefaultOptiScalerChannel { get => Defaults.DefaultOptiScalerChannel; set => Defaults.DefaultOptiScalerChannel = value; }
        public string? DefaultOptiPatcherVersion { get => Defaults.DefaultOptiPatcherVersion; set => Defaults.DefaultOptiPatcherVersion = value; }
        public string? DefaultFakenvapiVersion { get => Defaults.DefaultFakenvapiVersion; set => Defaults.DefaultFakenvapiVersion = value; }
        public string? DefaultHelixSRVersion { get => Defaults.DefaultHelixSRVersion; set => Defaults.DefaultHelixSRVersion = value; }
        public string? DefaultNukemFGVersion { get => Defaults.DefaultNukemFGVersion; set => Defaults.DefaultNukemFGVersion = value; }
        public string? DefaultRenodxVersion { get => Defaults.DefaultRenodxVersion; set => Defaults.DefaultRenodxVersion = value; }
        public string? DefaultInjectionMethod { get => Defaults.DefaultInjectionMethod; set => Defaults.DefaultInjectionMethod = value; }
        public string? DefaultDxgiSpoofing { get => Defaults.DefaultDxgiSpoofing; set => Defaults.DefaultDxgiSpoofing = value; }
        public string DefaultDlssNrOnAmdMode { get => Defaults.DefaultDlssNrOnAmdMode; set => Defaults.DefaultDlssNrOnAmdMode = value; }
        public string? DefaultDlssNrOnAmdDanielVersion { get => Defaults.DefaultDlssNrOnAmdDanielVersion; set => Defaults.DefaultDlssNrOnAmdDanielVersion = value; }
        /// <summary>Obsolete wrapper pin, kept only so existing config files load.</summary>
        public string? DefaultDlssNrOnAmdWrapperVersion { get => Defaults.DefaultDlssNrOnAmdWrapperVersion; set => Defaults.DefaultDlssNrOnAmdWrapperVersion = value; }
        public string? DefaultAmdNrBridgeVersion { get => Defaults.DefaultAmdNrBridgeVersion; set => Defaults.DefaultAmdNrBridgeVersion = value; }
        public UpscalingQualityPreset? DefaultUpscalingQualityPreset { get => Defaults.DefaultUpscalingQualityPreset; set => Defaults.DefaultUpscalingQualityPreset = value; }
        public double? DefaultUpscalingCustomRatio { get => Defaults.DefaultUpscalingCustomRatio; set => Defaults.DefaultUpscalingCustomRatio = value; }
        public OutputUpscalerBackend? DefaultOutputUpscalerBackend { get => Defaults.DefaultOutputUpscalerBackend; set => Defaults.DefaultOutputUpscalerBackend = value; }
        public GameFrameGenerationSettings? DefaultFrameGenerationSettings { get => Defaults.DefaultFrameGenerationSettings; set => Defaults.DefaultFrameGenerationSettings = value; }
        public bool Fsr4SwapAskEveryTime { get => Defaults.Fsr4SwapAskEveryTime; set => Defaults.Fsr4SwapAskEveryTime = value; }
        public List<string> Fsr4SwapDefaultFileKeys { get => Defaults.Fsr4SwapDefaultFileKeys; set => Defaults.Fsr4SwapDefaultFileKeys = value; }
        public List<string> CustomOptiScalerVersions { get => Defaults.CustomOptiScalerVersions; set => Defaults.CustomOptiScalerVersions = value; }
        public List<string> CustomExtrasVersions { get => Defaults.CustomExtrasVersions; set => Defaults.CustomExtrasVersions = value; }
        public Dictionary<string, Fsr4DllVariant> CustomExtrasVariants { get => Defaults.CustomExtrasVariants; set => Defaults.CustomExtrasVariants = value; }

        // ── Scan settings ─────────────────────────────────────────────────────
        public ScanSourcesConfig ScanSources { get => Scanning.ScanSources; set => Scanning.ScanSources = value; }
        public string SteamGridDBApiKey { get => Scanning.SteamGridDBApiKey; set => Scanning.SteamGridDBApiKey = value; }
        public string LastCoverSearchApiKey { get => Scanning.LastCoverSearchApiKey; set => Scanning.LastCoverSearchApiKey = value; }
        public List<ScanExclusion> ScanExclusions { get => Scanning.ScanExclusions; set => Scanning.ScanExclusions = value; }

        /// <summary>Network and proxy settings.</summary>
        public NetworkConfig Network { get => Connections.Values; set => Connections.Values = value; }

        // ── Migration / update bookkeeping ────────────────────────────────────
        public string? LastMigratedAppVersion { get => Migration.LastMigratedAppVersion; set => Migration.LastMigratedAppVersion = value; }
        public string? LastSeenAppVersion { get => Migration.LastSeenAppVersion; set => Migration.LastSeenAppVersion = value; }
        public bool HasSeenQuickTour { get => Migration.HasSeenQuickTour; set => Migration.HasSeenQuickTour = value; }
        public DateTime? LastApiCheckTime { get => Migration.LastApiCheckTime; set => Migration.LastApiCheckTime = value; }
        public DateTime? LastCompatListCheckTime { get => Migration.LastCompatListCheckTime; set => Migration.LastCompatListCheckTime = value; }
        public DateTime? LastRenodxModsCheckTime { get => Migration.LastRenodxModsCheckTime; set => Migration.LastRenodxModsCheckTime = value; }
        public string? LastNotifiedUpdateVersion { get => Migration.LastNotifiedUpdateVersion; set => Migration.LastNotifiedUpdateVersion = value; }
        public bool UpdateNotificationDismissed { get => Migration.UpdateNotificationDismissed; set => Migration.UpdateNotificationDismissed = value; }
    }

    /// <summary>
    /// Version information for all components
    /// </summary>
    public class ComponentVersions
    {
        public string? OptiScalerVersion { get; set; }
        public string? FakenvapiVersion { get; set; }
        public string? NukemFGVersion { get; set; }
        public string? HelixSRVersion { get; set; }
    }

    /// <summary>
    /// A single OptiScaler release entry stored in the local releases cache.
    /// Only metadata is stored — no binaries are downloaded at this stage.
    /// </summary>
    public class OptiScalerReleaseEntry
    {
        public string Version { get; set; } = string.Empty;
        public string? DownloadUrl { get; set; }
        public bool IsBeta { get; set; }
        /// <summary>Nightly builds are intentionally separate from beta prereleases.</summary>
        public bool IsNightly { get; set; }
        public bool IsLatestStable { get; set; }
        public bool IsLatestBeta { get; set; }
        public bool IsLatestNightly { get; set; }
    }

    /// <summary>
    /// Local cache of OptiScaler release metadata fetched from GitHub.
    /// Updated on each successful API call and merged with existing entries.
    /// </summary>
    public class OptiScalerReleasesCache
    {
        public DateTime LastUpdated { get; set; } = DateTime.MinValue;
        public List<OptiScalerReleaseEntry> Releases { get; set; } = new();
    }

    /// <summary>
    /// FSR 4 model variant represented by a DLL package.
    /// </summary>
    public enum Fsr4DllVariant
    {
        Int8 = 0,
        Fp8 = 1
    }

    /// <summary>
    /// A single OptiScaler Extras (FSR 4 DLL) release entry stored in the local cache.
    /// </summary>
    public class ExtrasReleaseEntry
    {
        public string Version { get; set; } = string.Empty;
        public string? DownloadUrl { get; set; }
        public bool IsLatest { get; set; }
        public Fsr4DllVariant Variant { get; set; } = Fsr4DllVariant.Int8;
    }

    /// <summary>
    /// Local cache of OptiScaler Extras release metadata.
    /// </summary>
    public class ExtrasReleasesCache
    {
        public DateTime LastUpdated { get; set; } = DateTime.MinValue;
        public List<ExtrasReleaseEntry> Releases { get; set; } = new();
    }

    /// <summary>
    /// A release entry with the metadata every cached component has in common. The JSON property
    /// names and order here are part of the on-disk cache contract: existing
    /// *_cache.json files must keep deserializing and re-serialize byte-for-byte.
    /// </summary>
    public class ReleaseEntry
    {
        public string Version { get; set; } = string.Empty;
        public string? DownloadUrl { get; set; }
        public bool IsLatest { get; set; }
    }

    /// <summary>
    /// Generic release metadata cache. The concrete subclasses below exist only so the source
    /// generated JSON context can name each cache type; their wire format is exactly
    /// <c>{ "LastUpdated": ..., "Releases": [...] }</c>.
    /// </summary>
    public class ReleaseCache<TEntry> where TEntry : ReleaseEntry
    {
        public DateTime LastUpdated { get; set; } = DateTime.MinValue;
        public List<TEntry> Releases { get; set; } = new();
    }

    /// <summary>
    /// A single OptiPatcher release entry stored in the local cache.
    /// </summary>
    public class OptiPatcherReleaseEntry : ReleaseEntry
    {
    }

    /// <summary>
    /// Local cache of OptiPatcher release metadata.
    /// </summary>
    public class OptiPatcherReleasesCache : ReleaseCache<OptiPatcherReleaseEntry>
    {
    }

    /// <summary>
    /// A single XeFGUnlock (XeSS Multi Frame Generation unlock plugin) release entry stored in
    /// the local cache.
    /// </summary>
    public class XeFGUnlockReleaseEntry : ReleaseEntry
    {
    }

    /// <summary>
    /// Local cache of XeFGUnlock release metadata.
    /// </summary>
    public class XeFGUnlockReleasesCache : ReleaseCache<XeFGUnlockReleaseEntry>
    {
    }

    /// <summary>
    /// A single HelixSR release entry stored in the local cache.
    /// </summary>
    public class HelixSRReleaseEntry : ReleaseEntry
    {
    }

    /// <summary>
    /// Local cache of HelixSR release metadata.
    /// </summary>
    public class HelixSRReleasesCache : ReleaseCache<HelixSRReleaseEntry>
    {
    }

    /// <summary>
    /// A single Fakenvapi release entry stored in the local cache.
    /// </summary>
    public class FakenvapiReleaseEntry : ReleaseEntry
    {
    }

    /// <summary>
    /// Local cache of Fakenvapi release metadata.
    /// </summary>
    public class FakenvapiReleasesCache : ReleaseCache<FakenvapiReleaseEntry>
    {
    }

    /// <summary>
    /// A single DLSS Enabler mirror release entry stored in the local cache.
    /// Sourced from the Optiscaler-Client/OptiScaler-DlssEnabler unofficial mirror repo.
    /// </summary>
    public class DlssEnablerMirrorReleaseEntry : ReleaseEntry
    {
    }

    /// <summary>
    /// Local cache of DLSS Enabler mirror release metadata.
    /// </summary>
    public class DlssEnablerMirrorReleasesCache : ReleaseCache<DlssEnablerMirrorReleaseEntry>
    {
    }

    /// <summary>
    /// A single NVIDIA Streamline SDK release entry stored in the local cache.
    /// </summary>
    public class StreamlineReleaseEntry : ReleaseEntry
    {
    }

    /// <summary>
    /// Local cache of Streamline SDK release metadata.
    /// </summary>
    public class StreamlineReleasesCache : ReleaseCache<StreamlineReleaseEntry>
    {
    }
}
