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
using System.IO.Compression;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using SharpCompress.Archives;
using SharpCompress.Common;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using OptiscalerClient.Services.Components;
using static OptiscalerClient.Services.Components.ComponentState;
using static OptiscalerClient.Helpers.HttpRetryHelper;

namespace OptiscalerClient.Services
{
    /// <summary>
    /// Manages OptiScaler, Fakenvapi, and NukemFG components
    /// </summary>
    public class ComponentManagementService
    {
        /// <summary>The tested INT8 FSR 4 build selected automatically for RDNA2 GPUs.</summary>
        public const string Rdna2PreferredExtrasVersion = "FSR_4.0.2c";
        private readonly ComponentServiceDependencies _deps;
        private readonly ComponentSession _session;
        private readonly ComponentReleaseCatalog _catalog;
        private readonly IGitHubReleaseSource _source;
        private readonly IReleaseDownloader _downloader;
        private readonly ISafeArchiveExtractor _extractor;
        private readonly IFsr4VariantPolicy _policy;
        private readonly IComponentUpdateCoordinator _coordinator;
        private HttpClient _httpClient => _deps.GetClient();

        /// <summary>The shared configuration store; injected into startup migration too.</summary>
        public IConfigStore ConfigStore => _session.ConfigStore;

        public AppConfiguration Config => _session.Config;


        public System.Collections.Generic.List<string> OptiScalerAvailableVersions
        {
            get
            {
                var baseList = _cachedOptiScalerVersions ?? GetDownloadedOptiScalerVersions();
                var custom = _session.Config.CustomOptiScalerVersions;
                if (custom.Count == 0) return baseList;
                var merged = new System.Collections.Generic.List<string>(baseList);
                foreach (var cv in custom)
                    if (!merged.Contains(cv, StringComparer.OrdinalIgnoreCase))
                        merged.Add(cv);
                return merged;
            }
        }
        public System.Collections.Generic.HashSet<string> BetaVersions => _cachedBetaVersions;
        public System.Collections.Generic.HashSet<string> NightlyVersions => _cachedNightlyVersions;

        /// <summary>
        /// Sentinel stored in DefaultExtrasVersion/DefaultFakenvapiVersion/DefaultNukemFGVersion to mean
        /// "always resolve to whatever is currently the latest available", set from Manage Default Versions.
        /// </summary>
        public const string LatestAvailableTag = Fsr4VariantHelper.LatestAvailableTag;
        /// <summary>
        /// From 4.1.2 on, AMD's signed SDK upscaler also carries the official INT8 model for RX 6000
        /// and RX 7000. Each such FP8 mirror release is listed a second time as an INT8 swap.
        /// </summary>

        /// <summary>
        /// Effective OptiScaler default: the explicitly pinned version, or — when auto-latest is on —
        /// the latest version in Config.DefaultOptiScalerChannel (the tab that was showing in Manage
        /// Default Versions when "Latest version available" was saved). Previously this returned null
        /// for every "auto" case and every caller's own fallback was hardcoded to LatestStableVersion,
        /// so picking "Auto" while the Nightly/Beta tab was open silently installed latest Stable
        /// instead — this is the single place that now gets it right for every caller.
        /// </summary>
        public string? EffectiveDefaultOptiScalerVersion =>
            !Config.AutoLatestOptiScalerDefault ? Config.DefaultOptiScalerVersion :
            Config.DefaultOptiScalerChannel switch
            {
                "nightly" => LatestNightlyVersion ?? LatestStableVersion,
                "beta" => LatestBetaVersion ?? LatestStableVersion,
                _ => LatestStableVersion
            };
        public string? LatestBetaVersion => _cachedLatestBetaVersion;
        public string? LatestNightlyVersion => _cachedLatestNightlyVersion;
        public string? LatestStableVersion => _cachedLatestStableVersion;

        /// <summary>All available FSR 4 DLL versions: remote releases plus any
        /// custom packages imported via ImportCustomExtrasArchiveAsync.</summary>
        public System.Collections.Generic.List<string> ExtrasAvailableVersions
        {
            get
            {
                var baseList = _cachedExtrasVersions ?? new System.Collections.Generic.List<string>();
                var custom = _session.Config.CustomExtrasVersions;
                if (custom.Count == 0) return baseList;
                var merged = new System.Collections.Generic.List<string>(baseList);
                foreach (var cv in custom)
                    if (!merged.Contains(cv, StringComparer.OrdinalIgnoreCase))
                        merged.Add(cv);
                return merged;
            }
        }
        /// <summary>The latest (first) Extras version tag, or null if none fetched yet.</summary>
        public string? LatestExtrasVersion => _cachedLatestExtrasVersion;

        /// <summary>
        /// Gets the tested INT8 build for RDNA2. Returning null is deliberate when it is unavailable:
        /// automatic selection must not substitute a different INT8 or an FP8 package.
        /// </summary>
        public string? GetRdna2PreferredExtrasVersion() => _policy.GetRdna2PreferredVersion();

        /// <summary>
        /// Gets the explicit model variant for a package. Existing cached/custom packages that
        /// predate variant metadata remain INT8 for backwards compatibility.
        /// </summary>
        public Fsr4DllVariant GetExtrasDllVariant(string version) => _policy.GetVariant(version);

        public string GetExtrasDllDisplayName(string version) => _policy.GetDisplayName(version);

        public static bool IsSdkInt8Extras(string version) => Fsr4VariantHelper.IsSdkInt8Extras(version);

        private static string GetExtrasSourceTag(string version) => Fsr4VariantHelper.GetExtrasSourceTag(version);

        /// <summary>Leaked INT8 packages need the amdxc64 companion and forcing keys; SDK INT8 builds do not.</summary>
        public bool UsesLegacyFsr4Int8Fallback(string version) => _policy.UsesLegacyFsr4Int8Fallback(version);

        /// <summary>"Latest" resolves within the variant tab it was saved from.</summary>
        public Fsr4DllVariant GetDefaultExtrasVariant(string version) => _policy.GetDefaultVariant(version);

        /// <summary>Newest version in the list, skipping SDK INT8 builds the GPU cannot run.</summary>
        public static string? GetLatestExtrasVersion(System.Collections.Generic.IEnumerable<string> versions, GpuInfo? gpu) =>
            Fsr4VariantHelper.GetLatestExtrasVersion(versions, gpu);

        /// <summary>Automatic pick: the newest usable build, or the tested INT8 build on RDNA2
        /// cards without SDK INT8 support.</summary>
        public string? GetAutomaticExtrasVersion(System.Collections.Generic.IEnumerable<string> versions, GpuInfo? gpu, bool isRdna2)
            => _policy.GetAutomaticVersion(versions, gpu, isRdna2);

        public System.Collections.Generic.List<string> ExtrasDownloadedVersions
            => GetDownloadedExtrasVersions();

        /// <summary>All available OptiPatcher versions from the remote cache.</summary>
        public System.Collections.Generic.List<string> OptiPatcherAvailableVersions
            => _cachedOptiPatcherVersions ?? new System.Collections.Generic.List<string>();
        /// <summary>The latest OptiPatcher version tag, or null if none fetched yet.</summary>
        public string? LatestOptiPatcherVersion => _cachedLatestOptiPatcherVersion;

        /// <summary>The latest XeFGUnlock version tag, or null if none fetched yet. No version
        /// picker — this plugin is always auto-installed at its latest release when needed.</summary>
        public string? LatestXeFGUnlockVersion => _cachedLatestXeFGUnlockVersion;

        /// <summary>All available Fakenvapi versions from the remote cache.</summary>
        public System.Collections.Generic.List<string> FakenvapiAvailableVersions
            => _cachedFakenvapiVersions ?? new System.Collections.Generic.List<string>();
        /// <summary>The latest Fakenvapi version tag, or null if none fetched yet.</summary>
        public string? LatestFakenvapiVersion => _cachedLatestFakenvapiVersion;
        /// <summary>All available HelixSR versions from the remote cache.</summary>
        public System.Collections.Generic.List<string> HelixSRAvailableVersions
            => _cachedHelixSRVersions ?? new System.Collections.Generic.List<string>();
        /// <summary>The latest HelixSR version tag, or null if none fetched yet.</summary>
        public string? LatestHelixSRVersion => _cachedLatestHelixSRVersion;

        /// <summary>All DLSS Enabler versions known from the unofficial mirror repo's releases
        /// (whether downloaded locally yet or not) — the "Mirror" tab in version pickers.</summary>
        public System.Collections.Generic.List<string> DlssEnablerMirrorAvailableVersions
            => _cachedDlssEnablerMirrorVersions ?? new System.Collections.Generic.List<string>();
        /// <summary>The latest DLSS Enabler mirror version tag, or null if none fetched yet.</summary>
        public string? LatestDlssEnablerMirrorVersion => _cachedLatestDlssEnablerMirrorVersion;

        /// <summary>All Streamline SDK versions known from NVIDIA's own releases (whether downloaded
        /// locally yet or not) — fetched once at startup alongside every other component instead of
        /// per-install (see FetchStreamlineReleasesAsync, called from CheckForUpdatesAsync).</summary>
        public System.Collections.Generic.List<string> StreamlineAvailableVersions
            => _cachedStreamlineVersions ?? new System.Collections.Generic.List<string>();
        /// <summary>The latest Streamline SDK version tag, or null if none fetched yet.</summary>
        public string? LatestStreamlineVersion => _cachedLatestStreamlineVersion;

        public string? OptiScalerVersion => _session.LocalVersions.OptiScalerVersion;
        public string? FakenvapiVersion => _session.LocalVersions.FakenvapiVersion;
        public string? NukemFGVersion => _session.LocalVersions.NukemFGVersion;
        public string? HelixSRVersion => _session.LocalVersions.HelixSRVersion;

        public bool IsOptiScalerUpdateAvailable => _session.IsOptiScalerUpdateAvailable;
        public bool IsFakenvapiUpdateAvailable => _session.IsFakenvapiUpdateAvailable;
        public bool IsNukemFGUpdateAvailable => _session.IsNukemFGUpdateAvailable;

        /// <summary>
        /// True if the NukemFG DLL is present in local cache.
        /// </summary>
        public bool IsNukemFGInstalled => File.Exists(GetNukemFGDllPath());

        public event Action? OnStatusChanged;
        public Exception? LastError => _session.LastError;

        public ComponentManagementService()
            : this(new ComponentServiceDependencies())
        {
        }

        /// <summary>Testable constructor: the facade keeps one public parameterless entry point,
        /// while collaborators and transport seams can be replaced without touching the UI.</summary>
        public ComponentManagementService(ComponentServiceDependencies dependencies)
        {
            _deps = dependencies ?? throw new ArgumentNullException(nameof(dependencies));
            _session = new ComponentSession(_deps);
            _session.StatusChanged += RaiseStatusChanged;
            Directory.CreateDirectory(_session.CacheDir);
            _session.LoadConfiguration();
            NetworkService.Configure(_session.Config.Network);
            _session.LoadLocalVersions();

            _policy = _deps.VariantPolicy ?? new Fsr4VariantPolicy(_session);
            _source = _deps.ReleaseSource ?? new GitHubReleaseSource(_session, _deps, _policy);
            _catalog = new ComponentReleaseCatalog(_session, _deps);
            _downloader = _deps.Downloader ?? new ReleaseDownloader(_deps);
            _extractor = _deps.ArchiveExtractor ?? new SafeArchiveExtractor();
            _coordinator = new ComponentUpdateCoordinator(_session, _deps, _source, _catalog, _policy);
            _catalog.LoadAll();
        }

        public void SaveConfiguration() => _session.SaveConfiguration();

        private void SaveLocalVersions() => _session.SaveLocalVersions();
        private void LoadReleasesCache() => _catalog.LoadReleasesCache();

        private void SaveReleasesCache() => _catalog.SaveReleasesCache();

        // ── Extras (FSR 4 Swap) cache ──────────────────────────────────────────────

        private void LoadExtrasCache() => _catalog.LoadExtrasCache();

        private void SaveExtrasCache() => _catalog.SaveExtrasCache();

        /// <summary>Merges a freshly fetched FSR 4 Swap listing (FP16 + FP8 combined) into the
        /// persistent cache — add new, never remove old — and refreshes the in-memory version list.
        /// Shared by CheckForUpdatesAsync's startup batch and ResolveLatestExtrasVersionAsync.</summary>
        private void MergeExtrasReleases(System.Collections.Generic.List<ExtrasReleaseEntry> fetched)
            => _catalog.MergeExtrasReleases(fetched);

        /// <summary>On-demand "latest" resolution within one variant, fetching only when that variant
        /// has no cached entries yet.</summary>
        public async Task<string?> ResolveLatestExtrasVersionAsync(Fsr4DllVariant variant, GpuInfo? gpu = null)
        {
            if (!ExtrasAvailableVersions.Any(v => GetExtrasDllVariant(v) == variant))
                MergeExtrasReleases((await FetchExtrasReleasesAsync()).Concat(await FetchExtrasFp8ReleasesAsync()).ToList());

            return GetLatestExtrasVersion(ExtrasAvailableVersions.Concat(GetDownloadedExtrasVersions())
                .Where(v => GetExtrasDllVariant(v) == variant), gpu);
        }

        private void RebuildInMemoryExtrasCache() => _catalog.RebuildInMemoryExtrasCache();

        /// <summary>
        /// Merges newly fetched release entries into the persistent cache.
        /// Adds any versions not already present; never removes existing ones.
        /// </summary>
        private void MergeIntoReleasesCache(System.Collections.Generic.IEnumerable<OptiScalerReleaseEntry> newEntries)
            => _catalog.MergeIntoReleasesCache(newEntries);


        private void RebuildInMemoryCacheFromReleases() => _catalog.RebuildInMemoryCacheFromReleases();

        // ── Download helpers ─────────────────────────────────────────────────────

        private void Log(string message) => _deps.Diagnostics.Log(message);
        private void Log(Func<string> messageFactory) => _deps.Diagnostics.Log(messageFactory);

        private void RaiseStatusChanged() => OnStatusChanged?.Invoke();

        /// <summary>Legacy static download seam still used by other services; shares the one
        /// downloader implementation rather than a second streaming path.</summary>
        internal static Task StreamToFileAsync(
            Func<HttpClient> getClient, string url, string destPath,
            IProgress<double>? progress = null, long estimatedBytes = 20 * 1024 * 1024,
            int maxRetries = 3, int timeoutSeconds = 120,
            CancellationToken cancellationToken = default)
            => ReleaseDownloader.StreamToFileAsyncStatic(
                getClient, url, destPath, progress, estimatedBytes, maxRetries, timeoutSeconds,
                cancellationToken);

        public async Task CheckForUpdatesAsync() => await _coordinator.CheckForUpdatesAsync();

        private Task<string?> CheckComponentUpdateAsync(string componentName, RepositoryConfig config)
            => _source.CheckComponentUpdateAsync(componentName, config);

        private Task<System.Collections.Generic.List<OptiScalerReleaseEntry>> FetchAllReleasesWithUrlAsync(
            RepositoryConfig config, bool isBeta, bool isNightly = false)
            => _source.FetchAllReleasesWithUrlAsync(config, isBeta, isNightly);

        private Task<System.Collections.Generic.List<OptiScalerReleaseEntry>> FetchOptiScalerReleasesSafelyAsync(
            RepositoryConfig config, bool isBeta, bool isNightly = false)
            => _source.FetchOptiScalerReleasesSafelyAsync(config, isBeta, isNightly);

        // ── OptiScaler Extras (FSR 4 Swap / FP8) ──────────────────────────────────

        private Task<System.Collections.Generic.List<ExtrasReleaseEntry>> FetchExtrasReleasesAsync()
            => _source.FetchExtrasReleasesAsync(_session.Config.OptiScalerExtras, "ExtrasVersions", null);

        private Task<System.Collections.Generic.List<ExtrasReleaseEntry>> FetchExtrasFp8ReleasesAsync()
            => _source.FetchExtrasReleasesAsync(_session.Config.OptiScalerExtrasFp8, "ExtrasFp8Versions", Fsr4DllVariant.Fp8);

        private Task<System.Collections.Generic.List<ExtrasReleaseEntry>> FetchExtrasReleasesFromRepoAsync(
            RepositoryConfig config, string logTag, Fsr4DllVariant? forcedVariant)
            => _source.FetchExtrasReleasesAsync(config, logTag, forcedVariant);

        /// <summary>
        /// Names of custom FSR 4 DLL packages imported by the user, mirroring CustomVersions
        /// for OptiScaler. Each name is a subdirectory under Cache/Extras/.
        /// </summary>
        public System.Collections.Generic.HashSet<string> CustomExtrasVersions
            => new(_session.Config.CustomExtrasVersions, StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// True if a cached Extras entry's DownloadUrl points at the FP8 repo but its stored Variant
        /// says otherwise — the signature left by the old merge bug that never refreshed Variant for
        /// an already-cached entry. Lets CheckForUpdatesAsync bypass its cooldown once to self-heal.
        /// </summary>
        private bool HasMistaggedExtrasVariant() => _policy.HasMistaggedVariant();

        private bool IsMissingExtrasVariant() => _policy.IsMissingVariant();

        private static Fsr4DllVariant InferFsr4DllVariant(string? source)
            => Fsr4VariantHelper.InferFsr4DllVariant(source);

        /// <summary>
        /// Returns the cache directory for a specific Extras (FSR 4 Swap) DLL version.
        /// </summary>
        public string GetExtrasDllCachePath(string version)
            => Path.Combine(_session.CacheDir, "Extras", SanitizeCacheSegment(version));

        /// <summary>
        /// Returns true if the DLL for the given Extras version is already cached.
        /// </summary>
        public bool IsExtrasDllCached(string version)
            => Fsr4Int8DllHelper.ExistsIn(GetExtrasDllCachePath(version));

        /// <summary>
        /// Imports a manually-picked FSR 4 DLL package (a .zip/.7z/.rar archive — never a loose .dll,
        /// so the file's origin/contents can always be verified) into its own Cache/Extras/{versionName}/
        /// folder, named after the source file — same convention as ImportCustomOptiScalerVersionAsync.
        /// Recognizes any combination of the known upscaler DLL names (legacy or current) plus the
        /// optional RDNA2 amdxc64.dll companion. Registers the new name in CustomExtrasVersions so it
        /// shows up in every FSR 4 DLL picker alongside real downloads. Returns the derived version name.
        /// </summary>
        public async Task<string> ImportCustomExtrasArchiveAsync(string sourcePath, Fsr4DllVariant variant = Fsr4DllVariant.Int8)
        {
            var fileName = Path.GetFileNameWithoutExtension(sourcePath);
            var versionName = "custom-" + SanitizeVersionName(fileName);
            var extractDir = GetExtrasDllCachePath(versionName);

            if (Directory.Exists(extractDir))
                Directory.Delete(extractDir, true);
            Directory.CreateDirectory(extractDir);

            try
            {
                await Task.Run(() => _extractor.ExtractMatching(sourcePath, extractDir, key =>
                {
                    var entryFileName = Path.GetFileName(key);
                    var isMainDll = Fsr4Int8DllHelper.IsKnownFileName(entryFileName);
                    var isCustomAmdxc64 = string.Equals(entryFileName,
                        Fsr4Int8DllHelper.CustomRdna2FileName, StringComparison.OrdinalIgnoreCase);
                    return isMainDll || isCustomAmdxc64 ? entryFileName : null;
                }));

                if (Fsr4Int8DllHelper.FindIn(extractDir) == null)
                    throw new InvalidOperationException(
                        $"No recognized FSR 4 DLL found in the selected archive. Expected one of: {string.Join(", ", Fsr4Int8DllHelper.KnownFileNames)}.");
            }
            catch
            {
                try { if (Directory.Exists(extractDir)) Directory.Delete(extractDir, true); }
                catch { /* best effort */ }
                throw;
            }

            if (!_session.Config.CustomExtrasVersions.Contains(versionName, StringComparer.OrdinalIgnoreCase))
            {
                _session.Config.CustomExtrasVersions.Add(versionName);
            }
            _session.Config.CustomExtrasVariants[versionName] = variant;
            SaveConfiguration();
            if (_cachedExtrasVersions != null && !_cachedExtrasVersions.Contains(versionName, StringComparer.OrdinalIgnoreCase))
                _cachedExtrasVersions.Add(versionName);

            return versionName;
        }

        /// <summary>
        /// Returns the cached path to the optional RDNA2 amdxc64.dll companion for the given Extras
        /// version, or null if that version's archive didn't include one (most don't, today).
        /// </summary>
        public string? GetCachedCustomAmdxc64Path(string version)
        {
            var path = Path.Combine(GetExtrasDllCachePath(version), Fsr4Int8DllHelper.CustomRdna2FileName);
            return File.Exists(path) ? path : null;
        }

        /// <summary>
        /// Downloads the Extras zip for the given version and extracts the FSR 4 Swap DLL
        /// (amd_fidelityfx_upscaler_dx12.dll or its newer name, amdxcffx64.dll) into the
        /// per-version cache folder. Returns the path to the extracted DLL file.
        /// </summary>
        public async Task<string> DownloadExtrasDllAsync(string version, IProgress<double>? progress = null)
        {
            var extractDir = GetExtrasDllCachePath(version);
            var cachedDllPath = Fsr4Int8DllHelper.FindIn(extractDir);

            if (cachedDllPath != null)
            {
                Log($"[ExtrasDownload] DLL for v{version} already cached at {cachedDllPath}");
                return cachedDllPath;
            }

            // Resolve download URL (cache first, then API). SDK INT8 entries download their FP8 release.
            var sourceTag = GetExtrasSourceTag(version);
            string? downloadUrl = _extrasCache.Releases
                .FirstOrDefault(r => string.Equals(r.Version, sourceTag, StringComparison.OrdinalIgnoreCase))
                ?.DownloadUrl;

            string? releaseJson = null;
            if (string.IsNullOrEmpty(downloadUrl))
            {
                // Try to fetch from API — check both the INT8 and FP8 repos since the cache
                // (the normal source of truth) is empty here.
                Log($"[ExtrasDownload] No cached URL for v{version}, trying API...");
                foreach (var config in new[] { _session.Config.OptiScalerExtras, _session.Config.OptiScalerExtrasFp8 })
                {
                    if (!string.IsNullOrEmpty(downloadUrl)) break;
                    var resolved = await _source.ResolveReleaseAssetAsync(
                        config, sourceTag, new[] { "v", "" }, ReleaseAssetSelector.ZipOr7z, "ExtrasDownload");
                    downloadUrl = resolved.Url;
                    releaseJson = resolved.Json;
                }
            }

            if (string.IsNullOrEmpty(downloadUrl))
                throw new VersionUnavailableException(version, "No downloadable asset found for this Extras version.");

            Directory.CreateDirectory(extractDir);

            var tempZip = Path.Combine(Path.GetTempPath(), $"Extras_{SanitizeCacheSegment(version)}_{Guid.NewGuid()}.zip");
            Log($"[ExtrasDownload] Downloading {downloadUrl}");

            try
            {
                await _downloader.DownloadAsync(new DownloadRequest(downloadUrl, tempZip, "ExtrasDownload")
                {
                    ReleaseJson = releaseJson,
                    Progress = progress,
                    EstimatedBytes = 20 * 1024 * 1024,
                });

                // Extract the target DLL (and, if bundled, the optional RDNA2 amdxc64.dll companion)
                // with path validation, off the UI thread.
                Log($"[ExtrasDownload] Extracting from {Path.GetFileName(tempZip)}");
                await Task.Run(() => _extractor.ExtractMatching(tempZip, extractDir, key =>
                {
                    var entryFileName = Path.GetFileName(key);
                    var isMainDll = Fsr4Int8DllHelper.IsKnownFileName(entryFileName);
                    var isCustomAmdxc64 = string.Equals(entryFileName,
                        Fsr4Int8DllHelper.CustomRdna2FileName, StringComparison.OrdinalIgnoreCase);
                    return isMainDll || isCustomAmdxc64 ? entryFileName : null;
                }));
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
            }

            var dllPath = Fsr4Int8DllHelper.FindIn(extractDir);
            if (dllPath == null)
                throw new Exception("FSR 4 Swap DLL not found inside the downloaded archive.");

            return dllPath;
        }

        /// <summary>
        /// All recognized FSR 4 files (Fsr4Int8DllHelper.KnownFileNames) present in the given
        /// version's package — a package can ship just the upscaler, or several FidelityFX SDK 2.0+
        /// split-effect DLLs together. Ensures the version is downloaded/extracted first. Excludes
        /// the RDNA2 companion (amdxc64.dll), which has its own separate source/flow.
        /// </summary>
        public async Task<System.Collections.Generic.List<string>> GetExtrasPackagedFileNamesAsync(string version, IProgress<double>? progress = null)
        {
            await DownloadExtrasDllAsync(version, progress);
            var dir = GetExtrasDllCachePath(version);
            return Fsr4Int8DllHelper.KnownFileNames.Where(n => File.Exists(Path.Combine(dir, n))).ToList();
        }

        // ── OptiPatcher cache ─────────────────────────────────────────────────────

        private void LoadOptiPatcherCache() => _catalog.OptiPatcher.Load();

        private void SaveOptiPatcherCache() => _catalog.OptiPatcher.Save();

        private void MergeOptiPatcherReleases(System.Collections.Generic.List<OptiPatcherReleaseEntry> fetched)
            => _catalog.OptiPatcher.Merge(fetched);
        /// <summary>Same on-demand "latest" resolution as ResolveLatestStreamlineVersionAsync.</summary>
        public async Task<string?> ResolveLatestOptiPatcherVersionAsync()
        {
            if (!string.IsNullOrEmpty(_cachedLatestOptiPatcherVersion))
                return _cachedLatestOptiPatcherVersion;

            MergeOptiPatcherReleases(await FetchOptiPatcherReleasesAsync());
            if (!string.IsNullOrEmpty(_cachedLatestOptiPatcherVersion))
                return _cachedLatestOptiPatcherVersion;

            return GetDownloadedOptiPatcherVersions().FirstOrDefault();
        }

        private void RebuildInMemoryOptiPatcherCache() => _catalog.RebuildInMemoryOptiPatcherCache();

        // ── XeFGUnlock cache ──────────────────────────────────────────────────────
        // Latest-only, no version picker — see ComponentManagementService.LatestXeFGUnlockVersion.

        private void LoadXeFGUnlockCache() => _catalog.XeFGUnlock.Load();

        private void SaveXeFGUnlockCache() => _catalog.XeFGUnlock.Save();

        private void MergeXeFGUnlockReleases(System.Collections.Generic.List<XeFGUnlockReleaseEntry> fetched)
            => _catalog.XeFGUnlock.Merge(fetched);

        /// <summary>Same on-demand "latest" resolution as ResolveLatestStreamlineVersionAsync: the
        /// startup fetch can be skipped by the cooldown or lost to GitHub's rate limit, and there is
        /// no picker for this component, so LatestXeFGUnlockVersion alone left the install dead.</summary>
        private async Task<string?> ResolveLatestXeFGUnlockVersionAsync()
        {
            if (!string.IsNullOrEmpty(_cachedLatestXeFGUnlockVersion))
                return _cachedLatestXeFGUnlockVersion;

            MergeXeFGUnlockReleases(await FetchXeFGUnlockReleasesAsync());
            return _cachedLatestXeFGUnlockVersion;
        }

        private void RebuildInMemoryXeFGUnlockCache() => _catalog.RebuildInMemoryXeFGUnlockCache();

        // ── Fakenvapi cache ───────────────────────────────────────────────────────

        private void LoadFakenvapiCache() => _catalog.Fakenvapi.Load();

        private void SaveFakenvapiCache() => _catalog.Fakenvapi.Save();

        private void MergeFakenvapiReleases(System.Collections.Generic.List<FakenvapiReleaseEntry> fetched)
            => _catalog.Fakenvapi.Merge(fetched);
        /// <summary>Same on-demand "latest" resolution as ResolveLatestStreamlineVersionAsync.</summary>
        public async Task<string?> ResolveLatestFakenvapiVersionAsync()
        {
            if (!string.IsNullOrEmpty(_cachedLatestFakenvapiVersion))
                return _cachedLatestFakenvapiVersion;

            MergeFakenvapiReleases(await FetchFakenvapiReleasesAsync());
            if (!string.IsNullOrEmpty(_cachedLatestFakenvapiVersion))
                return _cachedLatestFakenvapiVersion;

            return GetDownloadedFakenvapiVersions().FirstOrDefault();
        }

        private void RebuildInMemoryFakenvapiCache() => _catalog.RebuildInMemoryFakenvapiCache();

        private void LoadHelixSRCache() => _catalog.HelixSR.Load();

        private void SaveHelixSRCache() => _catalog.HelixSR.Save();

        private void RebuildInMemoryHelixSRCache() => _catalog.RebuildInMemoryHelixSRCache();

        private void MergeHelixSRReleases(System.Collections.Generic.List<HelixSRReleaseEntry> newReleases)
            => _catalog.MergeHelixSRReleases(newReleases);

        private Task<System.Collections.Generic.List<HelixSRReleaseEntry>> FetchHelixSRReleasesAsync()
            => _source.FetchHelixSRReleasesAsync(_session.Config.HelixSR);

        // ── DLSS Enabler mirror cache ────────────────────────────────────────────
        // Releases published by Optiscaler-Client/OptiScaler-DlssEnabler — an unofficial mirror of
        // the official DLSS Enabler builds (which are Nexus Mods-only). Each release is a zip
        // containing a single version.dll, tagged with the DLL's own embedded version.

        private void LoadDlssEnablerMirrorCache() => _catalog.DlssEnablerMirror.Load();

        private void SaveDlssEnablerMirrorCache() => _catalog.DlssEnablerMirror.Save();

        private void RebuildInMemoryDlssEnablerMirrorCache() => _catalog.RebuildInMemoryDlssEnablerMirrorCache();

        // ── Streamline SDK release cache ─────────────────────────────────────────
        // Fetched once at startup (CheckForUpdatesAsync) instead of per-install — see
        // FetchStreamlineReleasesAsync below and DownloadStreamlineAsync's per-version cache check.

        private void LoadStreamlineReleasesCache() => _catalog.Streamline.Load();

        private void SaveStreamlineReleasesCache() => _catalog.Streamline.Save();

        /// <summary>Merges a freshly fetched release listing into the persistent Streamline cache
        /// (add new, never remove old) and refreshes the in-memory version list. Called from the
        /// startup batch in CheckForUpdatesAsync and from ResolveLatestStreamlineVersionAsync's
        /// on-demand fetch, so both paths leave the picker and the cache in the same state.</summary>
        private void MergeStreamlineReleases(System.Collections.Generic.List<StreamlineReleaseEntry> fetched)
            => _catalog.MergeStreamlineReleases(fetched);

        /// <summary>
        /// Resolves "latest Streamline SDK" at download time: the list fetched at startup, else one
        /// live fetch right now (the startup batch is skipped entirely by the 15-minute cooldown, and
        /// its Streamline request is the 9th of eleven, so it is the first to lose to GitHub's
        /// unauthenticated rate limit — leaving LatestStreamlineVersion null for the whole session),
        /// else the newest version already in the local cache so an offline install still works.
        /// Returns null only when there is genuinely nothing to install.
        /// </summary>
        private async Task<string?> ResolveLatestStreamlineVersionAsync()
        {
            if (!string.IsNullOrEmpty(_cachedLatestStreamlineVersion))
                return _cachedLatestStreamlineVersion;

            MergeStreamlineReleases(await FetchStreamlineReleasesAsync());
            if (!string.IsNullOrEmpty(_cachedLatestStreamlineVersion))
                return _cachedLatestStreamlineVersion;

            return GetDownloadedStreamlineVersions().FirstOrDefault();
        }

        private void RebuildInMemoryStreamlineCache() => _catalog.RebuildInMemoryStreamlineCache();

        /// <summary>
        /// Fetches all releases from the DLSS Enabler mirror repo. Looks for a .zip asset per release.
        /// </summary>
        private Task<System.Collections.Generic.List<DlssEnablerMirrorReleaseEntry>> FetchDlssEnablerMirrorReleasesAsync()
            => _source.FetchDlssEnablerMirrorReleasesAsync(_session.Config.DlssEnablerMirror);

        /// <summary>
        /// Fetches recent NVIDIA Streamline SDK releases — same shape as
        /// FetchDlssEnablerMirrorReleasesAsync, called once at startup (CheckForUpdatesAsync) instead
        /// of per-install. Picks the first non-ARM "streamline-sdk-*.zip" asset per release (recent
        /// releases also publish "-aarch64"/"-arm64ec" builds with no bin/x64 directory at all).
        /// </summary>
        private Task<System.Collections.Generic.List<StreamlineReleaseEntry>> FetchStreamlineReleasesAsync()
            => _source.FetchStreamlineReleasesAsync(_session.Config.Streamline);

        /// <summary>
        /// Fetches all releases from the Fakenvapi repo. Looks for .zip or .7z assets.
        /// </summary>
        private Task<System.Collections.Generic.List<FakenvapiReleaseEntry>> FetchFakenvapiReleasesAsync()
            => _source.FetchFakenvapiReleasesAsync(_session.Config.Fakenvapi);

        /// <summary>
        /// Returns the cache directory for a specific Fakenvapi version.
        /// </summary>
        public string GetFakenvapiCachePath(string version)
            => Path.Combine(_session.CacheDir, "Fakenvapi", SanitizeCacheSegment(version));

        public string GetHelixSRCachePath(string version)
            => Path.Combine(_session.CacheDir, "HelixSR", SanitizeCacheSegment(version));

        public bool IsHelixSRCached(string version)
        {
            var dir = GetHelixSRCachePath(version);
            return Directory.Exists(dir) &&
                   (File.Exists(Path.Combine(dir, "OptiScaler.dll")) ||
                    Directory.EnumerateFiles(dir, "OptiScaler.dll", SearchOption.AllDirectories).Any());
        }

        public string GetHelixSRCachePath() => Path.Combine(_session.CacheDir, "HelixSR");

        /// <summary>
        /// HelixSR's release ZIP ships HelixSR\helixsr.dll WITHOUT its DLSS network: HelixSR's own setup
        /// builds it on the user's PC from NVIDIA's DLSS DLL and appends it to the DLL, ending the file
        /// with a 32-byte trailer that starts with "HXSRNET1" (see strip_network in HelixSR's
        /// setup/helixsr_install.py). Without it HLX DLSS does not run; HelixSR Scaler and HLX FSR 4 do.
        /// </summary>
        public static bool IsHelixSRNetworkBuilt(string cachePath)
        {
            try
            {
                var dll = Directory.EnumerateFiles(cachePath, "helixsr.dll", SearchOption.AllDirectories)
                    .FirstOrDefault(p => string.Equals(Path.GetFileName(Path.GetDirectoryName(p)), "HelixSR", StringComparison.OrdinalIgnoreCase));
                if (dll == null) return false;
                using var fs = File.OpenRead(dll);
                if (fs.Length < 32) return false;
                fs.Seek(-32, SeekOrigin.End);
                Span<byte> magic = stackalloc byte[8];
                fs.ReadExactly(magic);
                return magic.SequenceEqual("HXSRNET1"u8);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Returns a list of locally-cached HelixSR version names (subdirectory names under Cache/HelixSR/).
        /// </summary>
        public System.Collections.Generic.List<string> GetDownloadedHelixSRVersions()
        {
            var versions = new System.Collections.Generic.List<string>();
            var helixDir = GetHelixSRCachePath();
            if (!Directory.Exists(helixDir)) return versions;

            foreach (var dir in Directory.GetDirectories(helixDir))
            {
                if (Directory.EnumerateFiles(dir, "*.*", SearchOption.AllDirectories).Any())
                {
                    versions.Add(Path.GetFileName(dir));
                }
            }
            return versions.OrderByDescending(v => v, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public void DeleteHelixSRCache(string version)
        {
            var cachePath = GetHelixSRCachePath(version);
            if (Directory.Exists(cachePath))
            {
                Directory.Delete(cachePath, true);
            }
            // Clear the configured default if it pointed at the deleted version, mirroring
            // how DeleteOptiScalerCache clears custom versions.
            if (string.Equals(_session.Config.DefaultHelixSRVersion, version, StringComparison.OrdinalIgnoreCase))
            {
                _session.Config.DefaultHelixSRVersion = null;
                SaveConfiguration();
            }
            if (_session.LocalVersions.HelixSRVersion == version)
            {
                _session.LocalVersions.HelixSRVersion = GetDownloadedHelixSRVersions().FirstOrDefault();
                SaveLocalVersions();
            }
        }

        /// <summary>
        /// Returns true if the given Fakenvapi version is already cached locally.
        /// </summary>
        public bool IsFakenvapiCached(string version)
        {
            var dir = GetFakenvapiCachePath(version);
            return Directory.Exists(dir) && Directory.EnumerateFiles(dir, "fakenvapi.dll", SearchOption.AllDirectories).Any();
        }

        /// <summary>
        /// Downloads and extracts Fakenvapi for the given version into the per-version cache folder.
        /// Returns the full cache directory path.
        /// </summary>
        public async Task<string> DownloadFakenvapiAsync(string version, IProgress<double>? progress = null)
        {
            var cacheDir = GetFakenvapiCachePath(version);

            if (IsFakenvapiCached(version))
            {
                Log($"[FakenvapiDownload] v{version} already cached at {cacheDir}");
                return cacheDir;
            }

            // Resolve download URL (cache first, then API)
            string? downloadUrl = _fakenvapiCache.Releases
                .FirstOrDefault(r => string.Equals(r.Version, version, StringComparison.OrdinalIgnoreCase))
                ?.DownloadUrl;
            string? releaseJson = null;

            if (string.IsNullOrEmpty(downloadUrl))
            {
                var resolved = await _source.ResolveReleaseAssetAsync(
                    _session.Config.Fakenvapi, version, new[] { "v", "" },
                    ReleaseAssetSelector.ZipOr7zOrZipball, "FakenvapiDownload");
                downloadUrl = resolved.Url;
                releaseJson = resolved.Json;
            }

            if (string.IsNullOrEmpty(downloadUrl))
                throw new VersionUnavailableException(version, "No downloadable asset found for Fakenvapi.");

            var tempFile = Path.Combine(Path.GetTempPath(), $"Fakenvapi_{Guid.NewGuid()}.zip");
            try
            {
                Log($"[FakenvapiDownload] Downloading {downloadUrl}");
                await _downloader.DownloadAsync(new DownloadRequest(downloadUrl, tempFile, "FakenvapiDownload")
                {
                    ReleaseJson = releaseJson,
                    Progress = progress,
                });

                if (Directory.Exists(cacheDir))
                    Directory.Delete(cacheDir, true);
                Directory.CreateDirectory(cacheDir);

                await Task.Run(() => _extractor.ExtractAll(tempFile, cacheDir));

                Log($"[FakenvapiDownload] Extracted v{version} to {cacheDir}");
            }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            }

            return cacheDir;
        }

        /// <summary>
        /// Resolves and caches the current Fakenvapi release. This is used by OptiScaler Nightly,
        /// which ships without Fakenvapi while stable 0.9+ packages it themselves.
        /// </summary>
        public async Task<string> DownloadLatestFakenvapiAsync(IProgress<double>? progress = null)
        {
            // Prefer the release list already fetched at startup (see FetchFakenvapiReleasesAsync /
            // CheckForUpdatesAsync) instead of re-querying GitHub here — this fires on every Nightly
            // install that needs Fakenvapi, and unconditionally hitting /releases/latest each time is
            // what burns through the unauthenticated rate limit (same bug DownloadStreamlineAsync had
            // before it was fixed to do the same thing). Only fall back to a live lookup below if the
            // cache is genuinely empty (e.g. first run before any successful startup fetch).
            if (!string.IsNullOrEmpty(_cachedLatestFakenvapiVersion))
                return await DownloadFakenvapiAsync(_cachedLatestFakenvapiVersion, progress);

            var config = _session.Config.Fakenvapi;
            if (string.IsNullOrWhiteSpace(config.RepoOwner) || string.IsNullOrWhiteSpace(config.RepoName))
                throw new InvalidOperationException("The Fakenvapi repository is not configured.");

            try
            {
                var releaseUrl = $"https://api.github.com/repos/{config.RepoOwner}/{config.RepoName}/releases/latest";
                Log($"[FakenvapiDownload] Looking up latest release: {releaseUrl}");
                using var response = await _source.GetAsync(releaseUrl, maxRetries: 2, timeoutSeconds: 20);
                response.EnsureSuccessStatusCode();

                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                var tag = document.RootElement.TryGetProperty("tag_name", out var tagProperty)
                    ? tagProperty.GetString()
                    : null;
                var version = tag?.TrimStart('v', 'V');
                if (string.IsNullOrWhiteSpace(version))
                    throw new VersionUnavailableException("latest", "The latest Fakenvapi release has no tag.");

                return await DownloadFakenvapiAsync(version, progress);
            }
            catch (Exception ex)
            {
                _session.LastError = ex;
                Log($"[FakenvapiDownload] Failed to resolve latest release: {ex.Message}");
                throw;
            }
        }

        /// <summary>
        /// Returns a list of locally-cached Fakenvapi version names.
        /// Also migrates the legacy flat cache layout to a versioned layout if needed.
        /// </summary>
        public List<string> GetDownloadedFakenvapiVersions()
        {
            var versions = new List<string>();
            var fakenvapiDir = GetFakenvapiCachePath();
            if (!Directory.Exists(fakenvapiDir)) return versions;

            // Legacy migration: if nvapi64.dll exists directly in Fakenvapi/ (flat layout),
            // move everything into a "default" subdirectory.
            var legacyDll = Path.Combine(fakenvapiDir, "nvapi64.dll");
            if (File.Exists(legacyDll))
            {
                var defaultDir = Path.Combine(fakenvapiDir, "default");
                Directory.CreateDirectory(defaultDir);
                foreach (var file in Directory.GetFiles(fakenvapiDir))
                {
                    var destFile = Path.Combine(defaultDir, Path.GetFileName(file));
                    File.Move(file, destFile, true);
                }
                Log("[Fakenvapi] Migrated legacy flat cache to versioned layout (default).");
            }

            foreach (var dir in Directory.GetDirectories(fakenvapiDir))
            {
                var files = Directory.GetFiles(dir, "*.*", SearchOption.AllDirectories);
                if (files.Length > 0)
                {
                    versions.Add(Path.GetFileName(dir));
                }
            }
            return versions.OrderByDescending(v => v).ToList();
        }

        public void DeleteFakenvapiCache(string version)
        {
            var cachePath = GetFakenvapiCachePath(version);
            if (Directory.Exists(cachePath))
            {
                Directory.Delete(cachePath, true);
            }
        }

        /// <summary>
        /// Fetches all releases from the OptiPatcher repo. Looks for the OptiPatcher.asi asset.
        /// </summary>
        private Task<System.Collections.Generic.List<OptiPatcherReleaseEntry>> FetchOptiPatcherReleasesAsync()
            => _source.FetchOptiPatcherReleasesAsync(_session.Config.OptiPatcher);

        /// <summary>
        /// Returns the cache directory for a specific OptiPatcher version.
        /// </summary>
        public string GetOptiPatcherCachePath(string version)
            => Path.Combine(_session.CacheDir, "OptiPatcher", SanitizeCacheSegment(version));

        /// <summary>
        /// Returns true if OptiPatcher.asi for the given version is already cached.
        /// </summary>
        public bool IsOptiPatcherCached(string version)
            => File.Exists(Path.Combine(GetOptiPatcherCachePath(version), "OptiPatcher.asi"));

        /// <summary>
        /// Downloads OptiPatcher.asi for the given version into the per-version cache folder.
        /// Returns the full path to the cached OptiPatcher.asi file.
        /// </summary>
        public async Task<string> DownloadOptiPatcherAsync(string version, IProgress<double>? progress = null)
        {
            var cacheDir = GetOptiPatcherCachePath(version);
            var asiPath  = Path.Combine(cacheDir, "OptiPatcher.asi");

            if (File.Exists(asiPath))
            {
                Log($"[OptiPatcherDownload] OptiPatcher v{version} already cached at {asiPath}");
                return asiPath;
            }

            // Resolve download URL (cache first, then API)
            string? downloadUrl = _optiPatcherCache.Releases
                .FirstOrDefault(r => string.Equals(r.Version, version, StringComparison.OrdinalIgnoreCase))
                ?.DownloadUrl;
            string? releaseJson = null;

            if (string.IsNullOrEmpty(downloadUrl))
            {
                var resolved = await _source.ResolveReleaseAssetAsync(
                    _session.Config.OptiPatcher, version, new[] { "v", "" },
                    ReleaseAssetSelector.Asi, "OptiPatcherDownload");
                downloadUrl = resolved.Url;
                releaseJson = resolved.Json;
            }

            if (string.IsNullOrEmpty(downloadUrl))
                throw new VersionUnavailableException(version, "No OptiPatcher.asi asset found for this version.");

            Directory.CreateDirectory(cacheDir);

            Log($"[OptiPatcherDownload] Downloading {downloadUrl}");
            await _downloader.DownloadAsync(new DownloadRequest(downloadUrl, asiPath, "OptiPatcherDownload")
            {
                ReleaseJson = releaseJson,
                Progress = progress,
                EstimatedBytes = 5 * 1024 * 1024,
            });

            if (!File.Exists(asiPath))
                throw new Exception("OptiPatcher.asi was not downloaded correctly.");

            return asiPath;
        }

        /// <summary>
        /// Fetches releases from the XeFGUnlock repo (XeSS Multi Frame Generation unlock plugin).
        /// Looks for a .zip asset containing XeFGUnlock.asi — unlike OptiPatcher, the release isn't
        /// a bare .asi file.
        /// </summary>
        private Task<System.Collections.Generic.List<XeFGUnlockReleaseEntry>> FetchXeFGUnlockReleasesAsync()
            => _source.FetchXeFGUnlockReleasesAsync(_session.Config.XeFGUnlock);

        /// <summary>Returns the cache directory for a specific XeFGUnlock version.</summary>
        public string GetXeFGUnlockCachePath(string version)
            => Path.Combine(_session.CacheDir, "XeFGUnlock", SanitizeCacheSegment(version));

        /// <summary>
        /// Downloads and extracts XeFGUnlock.asi (and XeFGUnlock.ini, if the release bundles one)
        /// for the given version into the per-version cache folder. Returns the full path to the
        /// cached XeFGUnlock.asi file.
        /// </summary>
        public async Task<string> DownloadXeFGUnlockAsync(string version, IProgress<double>? progress = null)
        {
            // Empty means "latest" — see DownloadStreamlineAsync for why callers can reach this
            // with nothing resolved.
            if (string.IsNullOrWhiteSpace(version) || version == LatestAvailableTag)
            {
                version = await ResolveLatestXeFGUnlockVersionAsync()
                    ?? throw new VersionUnavailableException("latest",
                        "Could not resolve the latest XeSS MFG unlock plugin release. Check your internet " +
                        "connection and try again — GitHub also rate-limits anonymous requests for about an hour.");
            }

            var cacheDir = GetXeFGUnlockCachePath(version);
            var asiPath  = Path.Combine(cacheDir, "XeFGUnlock.asi");

            if (File.Exists(asiPath))
            {
                Log($"[XeFGUnlockDownload] XeFGUnlock v{version} already cached at {asiPath}");
                return asiPath;
            }

            // Resolve download URL (cache first, then API)
            string? downloadUrl = _xeFGUnlockCache.Releases
                .FirstOrDefault(r => string.Equals(r.Version, version, StringComparison.OrdinalIgnoreCase))
                ?.DownloadUrl;
            string? releaseJson = null;

            if (string.IsNullOrEmpty(downloadUrl))
            {
                var resolved = await _source.ResolveReleaseAssetAsync(
                    _session.Config.XeFGUnlock, version, new[] { "v", "" },
                    ReleaseAssetSelector.Zip, "XeFGUnlockDownload");
                downloadUrl = resolved.Url;
                releaseJson = resolved.Json;
            }

            if (string.IsNullOrEmpty(downloadUrl))
                throw new VersionUnavailableException(version, "No XeFGUnlock.zip asset found for this version.");

            Directory.CreateDirectory(cacheDir);

            var tempZip = Path.Combine(Path.GetTempPath(), $"XeFGUnlock_{SanitizeCacheSegment(version)}_{Guid.NewGuid()}.zip");
            Log($"[XeFGUnlockDownload] Downloading {downloadUrl}");

            try
            {
                await _downloader.DownloadAsync(new DownloadRequest(downloadUrl, tempZip, "XeFGUnlockDownload")
                {
                    ReleaseJson = releaseJson,
                    Progress = progress,
                    EstimatedBytes = 5 * 1024 * 1024,
                });

                await Task.Run(() => _extractor.ExtractMatching(tempZip, cacheDir, key =>
                {
                    var entryFileName = Path.GetFileName(key);
                    var isAsi = string.Equals(entryFileName, "XeFGUnlock.asi", StringComparison.OrdinalIgnoreCase);
                    var isIni = string.Equals(entryFileName, "XeFGUnlock.ini", StringComparison.OrdinalIgnoreCase);
                    return isAsi || isIni ? entryFileName : null;
                }));
            }
            finally
            {
                try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
            }

            if (!File.Exists(asiPath))
                throw new Exception("XeFGUnlock.asi was not found inside the downloaded archive.");

            return asiPath;
        }


        public async Task DownloadAndExtractAllAsync()
        {
            var errors = new System.Collections.Generic.List<string>();

            // Try to download each component independently
            try
            {
                // We no longer auto-download OptiScaler here. It's fetched per-version on demand.
            }
            catch (Exception ex)
            {
                errors.Add($"OptiScaler: {ex.Message}");
            }

            try
            {
                await DownloadAndExtractFakenvapiAsync();
            }
            catch (Exception ex)
            {
                errors.Add($"Fakenvapi: {ex.Message}");
            }

            // NukemFG is never downloaded automatically — it is always provided manually.
            // If the DLL is not present yet, we prompt the user here.
            if (!IsNukemFGInstalled)
            {
                bool provided = await ProvideNukemFGManuallyAsync(isUpdate: false);
                if (!provided)
                    errors.Add("NukemFG: Manual download was skipped.");
            }

            // If all failed, throw
            if (errors.Count == 3)
            {
                throw new Exception($"All downloads failed:\n{string.Join("\n", errors)}");
            }

            // If some failed, store in _session.LastError but don't throw
            if (errors.Count > 0)
            {
                _session.LastError = new Exception($"Some downloads failed:\n{string.Join("\n", errors)}");
            }
        }

        public async Task<string> DownloadOptiScalerAsync(string version, IProgress<double>? progress = null)
        {
            if (string.IsNullOrEmpty(version))
                throw new Exception("Version cannot be empty");

            var extractPath = GetOptiScalerCachePath(version);

            // Custom-imported versions (ImportCustomOptiScalerVersionAsync) are never published on
            // GitHub — "installing" one just points at the folder already extracted at import time.
            // Falling through to the GitHub lookup below for these always fails and surfaces a
            // misleading "check your internet connection" error.
            if (_session.Config.CustomOptiScalerVersions.Contains(version, StringComparer.OrdinalIgnoreCase))
            {
                if (Directory.Exists(extractPath) && Directory.EnumerateFiles(extractPath, "*", SearchOption.AllDirectories).Any())
                    return extractPath;
                throw new VersionUnavailableException(version, "Custom version files are missing. Re-import the archive from the Custom tab.");
            }

            if (Directory.Exists(extractPath) && Directory.EnumerateFiles(extractPath).Any())
            {
                Log($"[Download] OptiScaler v{version} already cached at {extractPath}");
                return extractPath; // Already downloaded
            }

            using var downloadLease = _downloader.TrackDownload(version);

            _session.LastError = null;
            Log($"[Download] Starting download of OptiScaler v{version}");
            Log($"[Download] Cache path: {extractPath}");

            try
            {
                // 1. Try to get the download URL from the local releases cache first
                string? cachedDownloadUrl = _releasesCache.Releases
                    .FirstOrDefault(r => string.Equals(r.Version, version, StringComparison.OrdinalIgnoreCase))
                    ?.DownloadUrl;

                // 2. Resolve the release in its channel. Nightly tags deliberately do not have a
                // semantic version or a v prefix, so the plain tag is always attempted too.
                HttpResponseMessage? response = null;
                string? json = null;
                string repoSource = "";

                bool apiAvailable = true;
                try
                {
                    var cachedEntry = _releasesCache.Releases.FirstOrDefault(
                        r => string.Equals(r.Version, version, StringComparison.OrdinalIgnoreCase));
                    var repositories = cachedEntry?.IsNightly == true
                        ? new[] { (Config: _session.Config.OptiScalerNightly, Label: "nightly") }
                        : new[]
                        {
                            (Config: _session.Config.OptiScaler, Label: "stable"),
                            (Config: _session.Config.OptiScalerBetas, Label: "beta"),
                            (Config: _session.Config.OptiScalerNightly, Label: "nightly")
                        };

                    foreach (var repository in repositories)
                    {
                        if (string.IsNullOrWhiteSpace(repository.Config.RepoOwner) ||
                            string.IsNullOrWhiteSpace(repository.Config.RepoName))
                            continue;

                        foreach (var tag in new[] { version, $"v{version}" }.Distinct(StringComparer.OrdinalIgnoreCase))
                        {
                            var url = $"https://api.github.com/repos/{repository.Config.RepoOwner}/{repository.Config.RepoName}/releases/tags/{tag}";
                            Log($"[Download] Trying {repository.Label} repo: {url}");
                            response = await _source.GetAsync(url, maxRetries: 2, timeoutSeconds: 20);
                            if (!response.IsSuccessStatusCode) continue;

                            repoSource = $" ({repository.Label} repo)";
                            json = await response.Content.ReadAsStringAsync();
                            break;
                        }
                        if (json != null) break;
                    }

                }
                catch (Exception networkEx)
                {
                    apiAvailable = false;
                    Log($"[Download] GitHub API unreachable: {networkEx.Message}");
                }

                string? downloadUrl = null;

                // 3. Parse download URL from API response if available
                if (json != null)
                {
                    Log($"[Download] Release found{repoSource} for OptiScaler v{version}");
                    using var doc = JsonDocument.Parse(json);

                    if (doc.RootElement.TryGetProperty("assets", out var assets))
                    {
                        foreach (var asset in assets.EnumerateArray())
                        {
                            if (asset.TryGetProperty("browser_download_url", out var urlProp))
                            {
                                var assetUrl = urlProp.GetString();
                                if (assetUrl != null && (assetUrl.EndsWith(".zip") || assetUrl.EndsWith(".7z")))
                                {
                                    downloadUrl = assetUrl;
                                    Log($"[Download] Found download asset: {Path.GetFileName(assetUrl)}");

                                    // Update cached URL if different/missing
                                    var cacheEntry = _releasesCache.Releases.FirstOrDefault(
                                        r => string.Equals(r.Version, version, StringComparison.OrdinalIgnoreCase));
                                    if (cacheEntry != null && string.IsNullOrEmpty(cacheEntry.DownloadUrl))
                                    {
                                        cacheEntry.DownloadUrl = downloadUrl;
                                        SaveReleasesCache();
                                    }
                                    break;
                                }
                            }
                        }
                    }
                }

                // 4. Fall back to cached URL if API didn't yield one
                if (downloadUrl == null && !string.IsNullOrEmpty(cachedDownloadUrl))
                {
                    downloadUrl = cachedDownloadUrl;
                    Log($"[Download] Using cached download URL for v{version}: {downloadUrl}");
                }

                // 5. Nothing to download from — surface a friendly error
                if (downloadUrl == null)
                {
                    string reason = apiAvailable
                        ? "No downloadable asset found for the specified OptiScaler version."
                        : "GitHub is unreachable and no cached URL is available for this version.";
                    throw new VersionUnavailableException(version, reason);
                }
                // Create folder
                Directory.CreateDirectory(extractPath);
                Log($"[Download] Created cache directory: {extractPath}");

                var tempZip = Path.Combine(Path.GetTempPath(), $"OptiScaler_{SanitizeCacheSegment(version)}_{Guid.NewGuid()}.zip");
                Log($"[Download] Streaming from: {Path.GetFileName(downloadUrl)}");

                try
                {
                    await _downloader.DownloadAsync(new DownloadRequest(downloadUrl, tempZip, "Download")
                    {
                        ReleaseJson = json,
                        Progress = progress,
                    });

                    // Extract with path traversal validation (off the UI thread)
                    Log($"[Extract] Starting extraction of {Path.GetFileName(tempZip)} to {extractPath}");
                    progress?.Report(-1); // sentinel: extraction phase started (indeterminate, no byte-level progress)
                    var extractStartTime = DateTime.Now;

                    var fileCount = await Task.Run(() => _extractor.ExtractAll(tempZip, extractPath));

                    var extractDuration = DateTime.Now - extractStartTime;
                    Log($"[Extract] Extraction completed: {fileCount} files in {extractDuration.TotalSeconds:F1}s");
                }
                finally
                {
                    try { if (File.Exists(tempZip)) File.Delete(tempZip); } catch { }
                    Log($"[Download] Temp file cleaned up: {Path.GetFileName(tempZip)}");
                }

                _session.LocalVersions.OptiScalerVersion = version; // update the locally assumed latest for other components
                SaveLocalVersions();
                Log($"[Download] OptiScaler v{version} download and extraction completed successfully");

                return extractPath;
            }
            catch (Exception ex)
            {
                _session.LastError = ex;
                Log($"[Download] ERROR: {ex.Message}");
                if (Directory.Exists(extractPath))
                {
                    Directory.Delete(extractPath, true);
                    Log($"[Download] Cleaned up cache directory due to error: {extractPath}");
                }
                throw;
            }
        }

        /// <summary>
        /// Downloads (if not already cached) a specific Streamline SDK release and caches only the
        /// runtime DLLs from its bin/x64 directory. OptiScaler Nightly uses these files at runtime;
        /// stable and beta releases deliberately do not call this method. The release list itself is
        /// fetched once at startup (see FetchStreamlineReleasesAsync / CheckForUpdatesAsync) — this
        /// method only resolves the one version's download URL (from that cached list, falling back to
        /// a single targeted per-tag lookup if it's missing there) and downloads/extracts it, mirroring
        /// DownloadDlssEnablerMirrorAsync's cache-first/API-fallback shape exactly.
        /// </summary>
        public async Task<string> DownloadStreamlineAsync(string version, IProgress<double>? progress = null)
        {
            // "Latest" arrives here as an empty string: every caller resolves LatestStreamlineVersion
            // first, and that is null until a startup release fetch has succeeded. Falling through to
            // the GitHub lookup below with an empty tag always fails and surfaced a misleading
            // "No streamline-sdk ZIP asset found for this version", which reads as "supply the ZIP
            // yourself". Resolve it here instead — same shape as the custom-OptiScaler guard in
            // DownloadOptiScalerAsync.
            if (string.IsNullOrWhiteSpace(version) || version == LatestAvailableTag)
            {
                version = await ResolveLatestStreamlineVersionAsync()
                    ?? throw new VersionUnavailableException("latest",
                        "Could not resolve the latest Streamline SDK release. Check your internet connection " +
                        "and try again — GitHub also rate-limits anonymous requests for about an hour.");
            }

            var cacheDir = GetStreamlineCachePath(version);
            if (IsStreamlineCached(version))
            {
                Log($"[Streamline] v{version} already cached at {cacheDir}");
                return cacheDir;
            }

            _session.LastError = null;
            try
            {
                string? downloadUrl = _streamlineReleasesCache.Releases
                    .FirstOrDefault(r => string.Equals(r.Version, version, StringComparison.OrdinalIgnoreCase))
                    ?.DownloadUrl;
                string? releaseJson = null;

                if (string.IsNullOrEmpty(downloadUrl))
                {
                    var resolved = await _source.ResolveReleaseAssetAsync(
                        _session.Config.Streamline, version, new[] { "v", "" },
                        ReleaseAssetSelector.StreamlineZip, "Streamline");
                    downloadUrl = resolved.Url;
                    releaseJson = resolved.Json;
                }

                if (string.IsNullOrEmpty(downloadUrl))
                    throw new VersionUnavailableException(version, "No streamline-sdk ZIP asset found for this version.");

                var cacheRoot = Path.Combine(_session.CacheDir, "Streamline");
                var tempArchive = Path.Combine(Path.GetTempPath(), $"Streamline_{Guid.NewGuid():N}.zip");
                var stagingDir = Path.Combine(cacheRoot, $".{SanitizeCacheSegment(version)}.{Guid.NewGuid():N}.partial");

                try
                {
                    Log($"[Streamline] Downloading {downloadUrl}");
                    await _downloader.DownloadAsync(new DownloadRequest(downloadUrl, tempArchive, "Streamline")
                    {
                        ReleaseJson = releaseJson,
                        Progress = progress,
                        EstimatedBytes = 230L * 1024 * 1024,
                        TimeoutSeconds = 600,
                    });

                    Directory.CreateDirectory(stagingDir);
                    var extractedCount = await Task.Run(() => _extractor.ExtractMatching(
                        tempArchive, stagingDir, key =>
                            StreamlineArchiveHelper.TryGetRuntimeRelativePath(key, out var relative)
                                ? relative
                                : null));

                    if (extractedCount == 0 || !File.Exists(Path.Combine(stagingDir, "sl.common.dll")))
                        throw new InvalidDataException($"Streamline v{version} does not contain the required bin/x64 runtime DLLs.");

                    if (Directory.Exists(cacheDir))
                        Directory.Delete(cacheDir, recursive: true);
                    Directory.Move(stagingDir, cacheDir);
                    Log($"[Streamline] Cached {extractedCount} runtime DLL(s) for v{version} at {cacheDir}");
                    return cacheDir;
                }
                finally
                {
                    try { if (File.Exists(tempArchive)) File.Delete(tempArchive); } catch { }
                    try { if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, recursive: true); } catch { }
                }
            }
            catch (Exception ex)
            {
                _session.LastError = ex;
                Log($"[Streamline] ERROR: {ex.Message}");
                throw;
            }
        }

        /// <summary>Returns whether the selected version belongs to the Nightly release channel.</summary>
        public bool IsNightlyOptiScalerVersion(string? version)
        {
            if (string.IsNullOrWhiteSpace(version))
                return false;

            return _cachedNightlyVersions.Contains(version) || _releasesCache.Releases.Any(r =>
                r.IsNightly && string.Equals(r.Version, version, StringComparison.OrdinalIgnoreCase));
        }

        public string GetStreamlineCachePath(string version)
            => Path.Combine(_session.CacheDir, "Streamline", SanitizeCacheSegment(version));

        public bool IsStreamlineCached(string version)
        {
            var cacheDir = GetStreamlineCachePath(version);
            return File.Exists(Path.Combine(cacheDir, "sl.common.dll")) &&
                   Directory.EnumerateFiles(cacheDir, "*.dll", SearchOption.AllDirectories).Any();
        }

        /// <summary>Returns locally-cached Streamline SDK versions (subdirectory names under Cache/Streamline/).</summary>
        public List<string> GetDownloadedStreamlineVersions()
        {
            var versions = new List<string>();
            var streamlineDir = Path.Combine(_session.CacheDir, "Streamline");
            if (!Directory.Exists(streamlineDir)) return versions;

            foreach (var dir in Directory.GetDirectories(streamlineDir))
            {
                if (!File.Exists(Path.Combine(dir, "sl.common.dll"))) continue;

                var name = Path.GetFileName(dir);
                if (name.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                {
                    // Older builds cached releases under their raw "v"-prefixed tag name;
                    // FetchStreamlineReleasesAsync normalizes to the bare number, so leaving
                    // this as-is would list the same version twice (and the "v" spelling
                    // can't be Version.TryParse'd, so it always sorted to the bottom).
                    var canonical = name.Substring(1);
                    var canonicalDir = Path.Combine(streamlineDir, canonical);
                    if (Directory.Exists(canonicalDir))
                        continue; // canonical copy already cached — drop the stale duplicate
                    try { Directory.Move(dir, canonicalDir); name = canonical; }
                    catch { /* leave as-is if rename fails (e.g. file in use) */ }
                }

                versions.Add(name);
            }

            static Version parseStreamlineVer(string v)
            {
                var clean = v.TrimStart('v');
                var dash = clean.IndexOf('-');
                if (dash >= 0) clean = clean[..dash];
                return Version.TryParse(clean, out var p) ? p : new Version(0, 0);
            }

            return versions
                .OrderByDescending(v => parseStreamlineVer(v))
                .ThenByDescending(v => v, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public void DeleteStreamlineCache(string version)
        {
            var cachePath = GetStreamlineCachePath(version);
            if (Directory.Exists(cachePath))
                Directory.Delete(cachePath, true);
        }

        // Remote release tags/keys become folder and file names. SafePath also neutralizes
        // separators and "." / "..", which Path.GetInvalidFileNameChars alone does not on Unix.
        private static string SanitizeCacheSegment(string value) => SafePath.SanitizeSegment(value);

        public static bool IsOptiScalerDownloadActive(string version)
            => ReleaseDownloader.IsDownloadActiveStatic(version);

        public async Task DownloadAndExtractFakenvapiAsync()
        {
            var version = _cachedLatestFakenvapiVersion ?? _session.RemoteVersions.FakenvapiVersion;
            if (version == null)
                throw new Exception("No remote version available for Fakenvapi");

            await DownloadFakenvapiAsync(version);

            _session.LocalVersions.FakenvapiVersion = version;
            SaveLocalVersions();
            _session.RaiseStatusChanged();
        }

        /// <summary>
        /// NukemFG cannot be downloaded automatically from GitHub.
        /// This method shows the manual file picker dialog so the user can
        /// provide the DLL directly. The DLL is stored in the local cache for
        /// future installs, and the provided version tag is saved to versions.json.
        /// </summary>
        /// <param name="isUpdate">True when the user is updating an existing DLL (vs. first install).</param>
        public async Task<bool> ProvideNukemFGManuallyAsync(bool isUpdate = false)
        {
            var targetVersion = _session.RemoteVersions.NukemFGVersion ?? "manual";

            try
            {
                bool confirmed = false;

                if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
                {
                    var dialog = new Views.ManualDownloadDialog("Nukem's DLSSG-to-FSR3 Mod", "dlssg_to_fsr3_amd_is_better.dll", GetNukemFGCachePath(), isUpdate);

                    if (desktop.MainWindow != null)
                    {
                        await dialog.ShowDialog(desktop.MainWindow);
                    }
                    else
                    {
                        dialog.Show();
                        // this isn't strictly awaited properly if there's no mainwindow, but fallback
                    }

                    confirmed = dialog.WasSuccessful;
                }

                if (confirmed)
                {
                    _session.LocalVersions.NukemFGVersion = targetVersion;
                    _session.IsNukemFGUpdateAvailable = false;
                    SaveLocalVersions();
                    _session.RaiseStatusChanged();
                }

                return confirmed;
            }
            catch (Exception ex)
            {
                _session.LastError = ex;
                return false;
            }
        }


        public string GetOptiScalerCachePath() => Path.Combine(_session.CacheDir, "OptiScaler", SanitizeCacheSegment(OptiScalerVersion ?? "latest"));
        public string GetOptiScalerCachePath(string version) => Path.Combine(_session.CacheDir, "OptiScaler", SanitizeCacheSegment(version));
        public string GetFakenvapiCachePath() => Path.Combine(_session.CacheDir, "Fakenvapi");
        /// <summary>Returns the cache directory for NukemFG files (legacy flat path).</summary>
        public string GetNukemFGCachePath() => Path.Combine(_session.CacheDir, "NukemFG");
        /// <summary>Returns the cache directory for a specific NukemFG version.</summary>
        public string GetNukemFGCachePath(string version) => Path.Combine(_session.CacheDir, "NukemFG", SanitizeCacheSegment(version));
        public string GetNukemFGDllPath() => Path.Combine(GetNukemFGCachePath(), "dlssg_to_fsr3_amd_is_better.dll");
        public string GetNukemFGDllPath(string version) => Path.Combine(GetNukemFGCachePath(version), "dlssg_to_fsr3_amd_is_better.dll");

        public System.Collections.Generic.List<string> GetDownloadedOptiScalerVersions()
        {
            var versions = new System.Collections.Generic.List<string>();
            var cachePath = Path.Combine(_session.CacheDir, "OptiScaler");
            if (Directory.Exists(cachePath))
            {
                foreach (var dir in Directory.GetDirectories(cachePath))
                {
                    var dirName = Path.GetFileName(dir);
                    if (dirName.Equals("D3D12_Optiscaler", StringComparison.OrdinalIgnoreCase) ||
                        dirName.Equals("DlssOverrides", StringComparison.OrdinalIgnoreCase) ||
                        dirName.Equals("Licenses", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (System.Linq.Enumerable.Any(dirName, char.IsDigit) || dirName.Equals("latest", StringComparison.OrdinalIgnoreCase) ||
                        _session.Config.CustomOptiScalerVersions.Contains(dirName, StringComparer.OrdinalIgnoreCase))
                    {
                        versions.Add(dirName);
                    }
                }
            }
            // Better to sort by length and alpha descending:
            versions.Sort((a, b) =>
            {
                var comparison = b.Length.CompareTo(a.Length);
                if (comparison == 0) return string.Compare(b, a, StringComparison.OrdinalIgnoreCase);
                return comparison;
            });
            return versions;
        }

        public void DeleteOptiScalerCache(string version)
        {
            var cachePath = Path.Combine(_session.CacheDir, "OptiScaler", SanitizeCacheSegment(version));
            if (Directory.Exists(cachePath))
            {
                Directory.Delete(cachePath, true);
            }
            // Also remove from custom versions list if present
            if (_session.Config.CustomOptiScalerVersions.Remove(version))
                SaveConfiguration();
            // Keep static cache in sync
            _cachedOptiScalerVersions?.Remove(version);
            if (_session.LocalVersions.OptiScalerVersion == version)
            {
                _session.LocalVersions.OptiScalerVersion = GetDownloadedOptiScalerVersions().FirstOrDefault();
                SaveLocalVersions();
            }
        }

        /// <summary>Returns the set of custom OptiScaler version names imported by the user.</summary>
        public System.Collections.Generic.HashSet<string> CustomVersions
            => new(_session.Config.CustomOptiScalerVersions, StringComparer.OrdinalIgnoreCase);

        /// <summary>True for OptiScaler builds that Setup NR's "Mod + OptiScaler" used to download from
        /// the discontinued MatheusGViana/dlss-5-amd-project and register as Custom versions under this
        /// prefix (that mode now uses official builds + AMD-NR-bridge). Still recognised so those
        /// legacy builds stay out of the user's Custom list and can be removed from
        /// CacheManagementWindow's "Modded" tab.</summary>
        public static bool IsAmdWrapperVersion(string version) =>
            version.StartsWith("custom-amd-presr-", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Imports a custom OptiScaler version from a 7z archive.
        /// Extracts to Cache/OptiScaler/{versionName}/ and registers it.
        /// </summary>
        public async Task<string> ImportCustomOptiScalerVersionAsync(string archivePath)
        {
            var fileName = Path.GetFileNameWithoutExtension(archivePath);
            var versionName = "custom-" + SanitizeVersionName(fileName);
            await ExtractArchiveToCustomOptiScalerVersionAsync(archivePath, versionName);
            return versionName;
        }

        /// <summary>
        /// Extraction+registration core for <see cref="ImportCustomOptiScalerVersionAsync"/> — target
        /// layout Cache/OptiScaler/{versionName}/ plus CustomOptiScalerVersions registration.
        /// </summary>
        private async Task ExtractArchiveToCustomOptiScalerVersionAsync(string archivePath, string versionName)
        {
            var targetDir = Path.Combine(_session.CacheDir, "OptiScaler", versionName);

            if (Directory.Exists(targetDir))
                Directory.Delete(targetDir, true);
            Directory.CreateDirectory(targetDir);

            try
            {
                // Random-access entry iteration with a common-prefix strip and the same SafePath
                // containment guard as every other archive call site.
                await Task.Run(() => _extractor.ExtractWithCommonPrefix(archivePath, targetDir));
            }
            catch
            {
                // Clean up partial extraction so the empty dir doesn't appear as a ghost version
                try { if (Directory.Exists(targetDir)) Directory.Delete(targetDir, true); }
                catch { /* best effort */ }
                throw;
            }

            // Register as custom version
            if (!_session.Config.CustomOptiScalerVersions.Contains(versionName, StringComparer.OrdinalIgnoreCase))
            {
                _session.Config.CustomOptiScalerVersions.Add(versionName);
                SaveConfiguration();
            }
            // Update static cache so other windows see the new version immediately
            if (_cachedOptiScalerVersions != null && !_cachedOptiScalerVersions.Contains(versionName, StringComparer.OrdinalIgnoreCase))
                _cachedOptiScalerVersions.Add(versionName);
        }


        internal static string SanitizeVersionName(string name) => SafePath.SanitizeSegment(name);


        public string GetVersionString()
        {
            var parts = new System.Collections.Generic.List<string>();

            if (!string.IsNullOrEmpty(OptiScalerVersion))
                parts.Add($"OptiScaler {OptiScalerVersion}");

            if (!string.IsNullOrEmpty(FakenvapiVersion))
                parts.Add($"Fakenvapi {FakenvapiVersion}");

            if (!string.IsNullOrEmpty(NukemFGVersion))
                parts.Add($"NukemFG {NukemFGVersion}");

            return parts.Count > 0 ? string.Join(" | ", parts) : "Not installed";
        }

        public System.Collections.Generic.List<string> GetDownloadedExtrasVersions()
        {
            var versions = new System.Collections.Generic.List<string>();
            var cachePath = Path.Combine(_session.CacheDir, "Extras");
            if (Directory.Exists(cachePath))
            {
                foreach (var dir in Directory.GetDirectories(cachePath))
                {
                    var dirName = Path.GetFileName(dir);
                    if (Fsr4Int8DllHelper.ExistsIn(dir))
                        versions.Add(dirName);
                }
            }
            return versions.OrderByDescending(v => v).ToList();
        }

        public System.Collections.Generic.List<string> GetDownloadedOptiPatcherVersions()
        {
            var versions = new System.Collections.Generic.List<string>();
            var cachePath = Path.Combine(_session.CacheDir, "OptiPatcher");
            if (Directory.Exists(cachePath))
            {
                foreach (var dir in Directory.GetDirectories(cachePath))
                {
                    var dirName = Path.GetFileName(dir);
                    if (File.Exists(Path.Combine(dir, "OptiPatcher.asi")))
                        versions.Add(dirName);
                }
            }
            return versions.OrderByDescending(v => v).ToList();
        }

        public void DeleteOptiPatcherCache(string version)
        {
            var cachePath = Path.Combine(_session.CacheDir, "OptiPatcher", SanitizeCacheSegment(version));
            if (Directory.Exists(cachePath))
            {
                Directory.Delete(cachePath, true);
            }
        }

        public void DeleteExtrasCache(string version)
        {
            var cachePath = Path.Combine(_session.CacheDir, "Extras", SanitizeCacheSegment(version));
            if (Directory.Exists(cachePath))
            {
                Directory.Delete(cachePath, true);
            }
            if (_session.Config.CustomExtrasVersions.Remove(version) | _session.Config.CustomExtrasVariants.Remove(version))
                SaveConfiguration();
        }

        /// <summary>
        /// Returns a list of locally-cached NukemFG version names (subdirectory names under Cache/NukemFG/).
        /// Also migrates the legacy flat cache layout to the new versioned layout if needed.
        /// </summary>
        public List<string> GetDownloadedNukemFGVersions()
        {
            var versions = new List<string>();
            var nukemDir = GetNukemFGCachePath();
            if (!Directory.Exists(nukemDir)) return versions;

            // Legacy migration: if dlssg_to_fsr3_amd_is_better.dll exists directly in NukemFG/,
            // move it into a "default" subdirectory.
            var legacyDll = Path.Combine(nukemDir, "dlssg_to_fsr3_amd_is_better.dll");
            if (File.Exists(legacyDll))
            {
                var defaultDir = Path.Combine(nukemDir, "default");
                Directory.CreateDirectory(defaultDir);
                File.Move(legacyDll, Path.Combine(defaultDir, "dlssg_to_fsr3_amd_is_better.dll"), true);
                Log("[NukemFG] Migrated legacy flat cache to versioned layout (default).");
            }

            foreach (var dir in Directory.GetDirectories(nukemDir))
            {
                var dll = Path.Combine(dir, "dlssg_to_fsr3_amd_is_better.dll");
                if (File.Exists(dll))
                {
                    versions.Add(Path.GetFileName(dir));
                }
            }
            static Version parseNukemVer(string v)
            {
                var clean = v.TrimStart('v');
                var dash = clean.IndexOf('-');
                if (dash >= 0) clean = clean[..dash];
                return Version.TryParse(clean, out var p) ? p : new Version(0, 0);
            }

            return versions
                .OrderByDescending(v => parseNukemVer(v))
                .ThenByDescending(v => v, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        public void DeleteNukemFGCache(string version)
        {
            var cachePath = GetNukemFGCachePath(version);
            if (Directory.Exists(cachePath))
            {
                Directory.Delete(cachePath, true);
            }
        }

        /// <summary>
        /// Imports a NukemFG version from a .zip archive.
        /// Extracts the archive, locates dlssg_to_fsr3_amd_is_better.dll, and caches it
        /// under Cache/NukemFG/{archiveName}/.
        /// </summary>
        public async Task<string> ImportNukemFGArchiveAsync(string archivePath)
        {
            var archiveName = Path.GetFileNameWithoutExtension(archivePath);
            // Sanitize folder name
            foreach (var c in Path.GetInvalidFileNameChars())
                archiveName = archiveName.Replace(c, '_');

            var versionDir = GetNukemFGCachePath(archiveName);
            Directory.CreateDirectory(versionDir);

            var tempExtractDir = Path.Combine(Path.GetTempPath(), "OptiScaler_NukemFG_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempExtractDir);

            try
            {
                await Task.Run(() => _extractor.ExtractAll(archivePath, tempExtractDir));

                // Find the target DLL anywhere in the extracted tree
                var dllFiles = Directory.GetFiles(tempExtractDir, "dlssg_to_fsr3_amd_is_better.dll", SearchOption.AllDirectories);
                if (dllFiles.Length == 0)
                {
                    // Cleanup on failure
                    if (Directory.Exists(versionDir)) Directory.Delete(versionDir, true);
                    throw new FileNotFoundException("The archive does not contain 'dlssg_to_fsr3_amd_is_better.dll'.");
                }

                File.Copy(dllFiles[0], Path.Combine(versionDir, "dlssg_to_fsr3_amd_is_better.dll"), true);
                Log($"[NukemFG] Imported version '{archiveName}' from archive.");
                return archiveName;
            }
            finally
            {
                // Cleanup temp extraction directory
                if (Directory.Exists(tempExtractDir))
                {
                    try { Directory.Delete(tempExtractDir, true); } catch { /* best-effort */ }
                }
            }
        }

        // ── DLSS Enabler (headless MFG provider) ─────────────────────────────
        // Manual import only, no remote release feed - same pattern as NukemFG above,
        // except the cache folder name is the user-given display name (not derived from
        // the archive/version), since there is nothing to key it off automatically.

        private static readonly string[] KnownDlssEnablerFileNames = { "version.dll", "dlss-enabler-headless.dll" };

        public string GetDlssEnablerCachePath() => Path.Combine(_session.CacheDir, "DlssEnabler");
        public string GetDlssEnablerCachePath(string name) => Path.Combine(_session.CacheDir, "DlssEnabler", SanitizeCacheSegment(name));
        public string GetDlssEnablerDllPath(string name) => Path.Combine(GetDlssEnablerCachePath(name), "dlss-enabler-headless.dll");

        public bool IsDlssEnablerCached(string name) => File.Exists(GetDlssEnablerDllPath(name));

        /// <summary>Returns locally-cached DLSS Enabler version names (subdirectory names under Cache/DlssEnabler/).</summary>
        public List<string> GetDownloadedDlssEnablerVersions()
        {
            var versions = new List<string>();
            var dlssEnablerDir = GetDlssEnablerCachePath();
            if (!Directory.Exists(dlssEnablerDir)) return versions;

            foreach (var dir in Directory.GetDirectories(dlssEnablerDir))
            {
                if (File.Exists(Path.Combine(dir, "dlss-enabler-headless.dll")))
                    versions.Add(Path.GetFileName(dir));
            }

            return versions.OrderBy(v => v, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public void DeleteDlssEnablerCache(string name)
        {
            var cachePath = GetDlssEnablerCachePath(name);
            if (Directory.Exists(cachePath))
                Directory.Delete(cachePath, true);
        }

        /// <summary>
        /// Imports a DLSS Enabler DLL from a direct .dll file or a .zip/.7z/.rar archive.
        /// Validates the target filename (version.dll or dlss-enabler-headless.dll), renames it to
        /// dlss-enabler-headless.dll, and caches it under Cache/DlssEnabler/{sanitized userGivenName}/.
        /// </summary>
        public async Task<string> ImportDlssEnablerAsync(string sourcePath, string userGivenName)
        {
            var sanitized = userGivenName.Trim();
            foreach (var c in Path.GetInvalidFileNameChars())
                sanitized = sanitized.Replace(c, '_');
            if (string.IsNullOrWhiteSpace(sanitized))
                throw new ArgumentException("A name is required.", nameof(userGivenName));
            // "Mirror" is reserved: it's the container directory for DownloadDlssEnablerMirrorAsync's
            // per-version subfolders. Allowing a Custom import with that exact name would let
            // DeleteDlssEnablerCache("Mirror") wipe out every downloaded Mirror version at once.
            if (string.Equals(sanitized, "Mirror", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("'Mirror' is a reserved name. Choose a different one.", nameof(userGivenName));

            var versionDir = GetDlssEnablerCachePath(sanitized);
            if (Directory.Exists(versionDir))
                throw new InvalidOperationException($"A DLSS Enabler version named '{sanitized}' already exists.");
            Directory.CreateDirectory(versionDir);

            var tempExtractDir = Path.Combine(Path.GetTempPath(), "OptiScaler_DlssEnabler_" + Guid.NewGuid().ToString("N"));

            try
            {
                string foundDll;
                if (sourcePath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                {
                    var fileName = Path.GetFileName(sourcePath);
                    if (!KnownDlssEnablerFileNames.Contains(fileName, StringComparer.OrdinalIgnoreCase))
                        throw new FileNotFoundException("Expected version.dll or dlss-enabler-headless.dll.");
                    foundDll = sourcePath;
                }
                else
                {
                    Directory.CreateDirectory(tempExtractDir);
                    await Task.Run(() => _extractor.ExtractAll(sourcePath, tempExtractDir));

                    var dllFiles = Directory.GetFiles(tempExtractDir, "*.dll", SearchOption.AllDirectories)
                        .Where(f => KnownDlssEnablerFileNames.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
                        .ToArray();
                    if (dllFiles.Length == 0)
                        throw new FileNotFoundException("The archive does not contain 'version.dll' or 'dlss-enabler-headless.dll'.");

                    foundDll = dllFiles[0];
                }

                File.Copy(foundDll, Path.Combine(versionDir, "dlss-enabler-headless.dll"), true);
                Log($"[DlssEnabler] Imported version '{sanitized}'.");
                return sanitized;
            }
            catch
            {
                if (Directory.Exists(versionDir)) Directory.Delete(versionDir, true);
                throw;
            }
            finally
            {
                if (Directory.Exists(tempExtractDir))
                {
                    try { Directory.Delete(tempExtractDir, true); } catch { /* best-effort */ }
                }
            }
        }

        // ── DLSS Enabler — Mirror versions ───────────────────────────────────
        // Versions downloaded from the Optiscaler-Client/OptiScaler-DlssEnabler unofficial mirror
        // (see FetchDlssEnablerMirrorReleasesAsync above). Kept in a separate "Mirror" subfolder so
        // they never collide with, or get confused for, a manually-imported "Custom" name.

        /// <summary>Prefix used to tag a GameFrameGenerationSettings.DlssEnablerVersion value as
        /// coming from the Mirror source rather than a manually-imported Custom one.</summary>
        public const string DlssEnablerMirrorTagPrefix = "mirror:";

        public static bool IsDlssEnablerMirrorTag(string? tag)
            => !string.IsNullOrEmpty(tag) && tag.StartsWith(DlssEnablerMirrorTagPrefix, StringComparison.OrdinalIgnoreCase);

        public static string BuildDlssEnablerMirrorTag(string version) => DlssEnablerMirrorTagPrefix + version;

        public static string StripDlssEnablerMirrorTag(string tag) => tag.Substring(DlssEnablerMirrorTagPrefix.Length);

        public string GetDlssEnablerMirrorCachePath() => Path.Combine(_session.CacheDir, "DlssEnabler", "Mirror");
        public string GetDlssEnablerMirrorCachePath(string version) => Path.Combine(_session.CacheDir, "DlssEnabler", "Mirror", SanitizeCacheSegment(version));
        public string GetDlssEnablerMirrorDllPath(string version) => Path.Combine(GetDlssEnablerMirrorCachePath(version), "dlss-enabler-headless.dll");

        public bool IsDlssEnablerMirrorCached(string version) => File.Exists(GetDlssEnablerMirrorDllPath(version));

        /// <summary>Returns locally-cached DLSS Enabler Mirror version names (subdirectory names under Cache/DlssEnabler/Mirror/).</summary>
        public List<string> GetDownloadedDlssEnablerMirrorVersions()
        {
            var versions = new List<string>();
            var dir = GetDlssEnablerMirrorCachePath();
            if (!Directory.Exists(dir)) return versions;

            foreach (var sub in Directory.GetDirectories(dir))
            {
                if (File.Exists(Path.Combine(sub, "dlss-enabler-headless.dll")))
                    versions.Add(Path.GetFileName(sub));
            }

            return versions.OrderBy(v => v, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public void DeleteDlssEnablerMirrorCache(string version)
        {
            var cachePath = GetDlssEnablerMirrorCachePath(version);
            if (Directory.Exists(cachePath))
                Directory.Delete(cachePath, true);
        }

        /// <summary>
        /// Downloads a DLSS Enabler build from the unofficial mirror for the given version and
        /// caches it under Cache/DlssEnabler/Mirror/{version}/dlss-enabler-headless.dll. No-op if
        /// already cached. Mirrors DownloadFakenvapiAsync's cache-first/API-fallback URL resolution.
        /// </summary>
        public async Task<string> DownloadDlssEnablerMirrorAsync(string version, IProgress<double>? progress = null)
        {
            var cacheDir = GetDlssEnablerMirrorCachePath(version);

            if (IsDlssEnablerMirrorCached(version))
            {
                Log($"[DlssEnablerMirrorDownload] v{version} already cached at {cacheDir}");
                return cacheDir;
            }

            string? downloadUrl = _dlssEnablerMirrorCache.Releases
                .FirstOrDefault(r => string.Equals(r.Version, version, StringComparison.OrdinalIgnoreCase))
                ?.DownloadUrl;

            string? releaseJson = null;
            if (string.IsNullOrEmpty(downloadUrl))
            {
                var resolved = await _source.ResolveReleaseAssetAsync(
                    _session.Config.DlssEnablerMirror, version, new[] { "v", "" },
                    ReleaseAssetSelector.Zip, "DlssEnablerMirrorDownload");
                downloadUrl = resolved.Url;
                releaseJson = resolved.Json;
            }

            if (string.IsNullOrEmpty(downloadUrl))
                throw new VersionUnavailableException(version, "No downloadable asset found on the DLSS Enabler mirror.");

            var tempFile = Path.Combine(Path.GetTempPath(), $"DlssEnablerMirror_{Guid.NewGuid()}.zip");
            var tempExtractDir = Path.Combine(Path.GetTempPath(), "OptiScaler_DlssEnablerMirror_" + Guid.NewGuid().ToString("N"));
            try
            {
                Log($"[DlssEnablerMirrorDownload] Downloading {downloadUrl}");
                await _downloader.DownloadAsync(new DownloadRequest(downloadUrl, tempFile, "DlssEnablerMirrorDownload")
                {
                    ReleaseJson = releaseJson,
                    Progress = progress,
                });

                Directory.CreateDirectory(tempExtractDir);
                await Task.Run(() => _extractor.ExtractAll(tempFile, tempExtractDir));

                var dllFiles = Directory.GetFiles(tempExtractDir, "*.dll", SearchOption.AllDirectories)
                    .Where(f => KnownDlssEnablerFileNames.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
                    .ToArray();
                if (dllFiles.Length == 0)
                    throw new FileNotFoundException("The mirror archive does not contain 'version.dll' or 'dlss-enabler-headless.dll'.");

                if (Directory.Exists(cacheDir))
                    Directory.Delete(cacheDir, true);
                Directory.CreateDirectory(cacheDir);
                File.Copy(dllFiles[0], Path.Combine(cacheDir, "dlss-enabler-headless.dll"), true);

                Log($"[DlssEnablerMirrorDownload] Extracted v{version} to {cacheDir}");
                return cacheDir;
            }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
                try { if (Directory.Exists(tempExtractDir)) Directory.Delete(tempExtractDir, true); } catch { }
            }
        }

        // ── RenoDX (experimental, opt-in — one addon cached per game, not a version library) ──
        // Unlike every other component above, RenoDX addons aren't interchangeable across games —
        // each game needs its own specific .addon64/.addon32 (see RenodxModsService, which resolves
        // the direct "Snapshot" download link per game from the RenoDX wiki's Mods page). The cache
        // folder is keyed by a sanitized game name/key rather than a version string, and a small
        // JSON ledger (renodx_cache.json) tracks the display name + real filename for each entry so
        // Local Versions can list "which game is this for" without having to reverse the sanitized
        // folder name.

        public string GetRenodxCachePath(string gameKey) => Path.Combine(_session.CacheDir, "Renodx", SanitizeVersionName(gameKey));

        /// <summary>Full path to the cached addon file for this game, or null if nothing is cached
        /// for it yet.</summary>
        public string? GetCachedRenodxAddonPath(string gameKey)
        {
            var entry = _renodxCache.Entries.FirstOrDefault(e => string.Equals(e.GameKey, gameKey, StringComparison.OrdinalIgnoreCase));
            if (entry == null) return null;
            var path = Path.Combine(GetRenodxCachePath(gameKey), entry.FileName);
            return File.Exists(path) ? path : null;
        }

        public List<RenodxCacheEntry> GetAllCachedRenodxEntries() => new(_renodxCache.Entries);

        public void DeleteRenodxCache(string gameKey)
        {
            var cachePath = GetRenodxCachePath(gameKey);
            if (Directory.Exists(cachePath))
                Directory.Delete(cachePath, true);

            _renodxCache.Entries.RemoveAll(e => string.Equals(e.GameKey, gameKey, StringComparison.OrdinalIgnoreCase));
            SaveRenodxCache();
        }

        private static bool LooksLikeValidAddon(string path)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (fs.Length < 2) return false;
                var b0 = fs.ReadByte();
                var b1 = fs.ReadByte();
                return b0 == 'M' && b1 == 'Z';
            }
            catch
            {
                return false;
            }
        }

        private void RegisterRenodxCacheEntry(string gameKey, string displayName, string fileName)
        {
            _renodxCache.Entries.RemoveAll(e => string.Equals(e.GameKey, gameKey, StringComparison.OrdinalIgnoreCase));
            _renodxCache.Entries.Add(new RenodxCacheEntry
            {
                GameKey = gameKey,
                DisplayName = displayName,
                FileName = fileName,
                CachedUtc = DateTime.UtcNow
            });
            SaveRenodxCache();
        }

        /// <summary>
        /// Downloads a RenoDX addon directly from its wiki "Snapshot" URL — a plain file GET, no
        /// GitHub API involved (see RenodxModsService). No-op/return-cached if already present.
        /// </summary>
        public async Task<string> DownloadRenodxAddonAsync(string snapshotUrl, string gameKey, string displayName, IProgress<double>? progress = null)
        {
            var existing = GetCachedRenodxAddonPath(gameKey);
            if (existing != null) return existing;

            var fileName = Path.GetFileName(new Uri(snapshotUrl).LocalPath);
            if (string.IsNullOrWhiteSpace(fileName)) fileName = "renodx.addon64";

            var cacheDir = GetRenodxCachePath(gameKey);
            var tempFile = Path.Combine(Path.GetTempPath(), $"Renodx_{Guid.NewGuid()}");
            try
            {
                Log($"[RenodxDownload] Downloading {snapshotUrl}");
                await _downloader.DownloadAsync(
                    new DownloadRequest(snapshotUrl, tempFile, "RenodxDownload") { Progress = progress });

                if (!LooksLikeValidAddon(tempFile))
                    throw new InvalidOperationException("The downloaded RenoDX addon looks corrupted or incomplete.");

                Directory.CreateDirectory(cacheDir);
                var destPath = Path.Combine(cacheDir, fileName);
                File.Copy(tempFile, destPath, true);

                RegisterRenodxCacheEntry(gameKey, displayName, fileName);
                Log($"[RenodxDownload] Cached '{fileName}' for '{displayName}'.");
                return destPath;
            }
            finally
            {
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            }
        }

        /// <summary>Manual "Add" flow from CacheManagementWindow's "renodx" section — copies a
        /// user-provided addon file as-is (no extraction, the wiki always links a bare
        /// .addon64/.addon32, never an archive).</summary>
        public Task<string> ImportRenodxAddonAsync(string sourcePath, string gameKey, string displayName)
        {
            if (!LooksLikeValidAddon(sourcePath))
                throw new InvalidOperationException("The selected file doesn't look like a valid addon.");

            var fileName = Path.GetFileName(sourcePath);
            var cacheDir = GetRenodxCachePath(gameKey);
            Directory.CreateDirectory(cacheDir);
            var destPath = Path.Combine(cacheDir, fileName);
            File.Copy(sourcePath, destPath, true);

            RegisterRenodxCacheEntry(gameKey, displayName, fileName);
            Log($"[Renodx] Imported '{fileName}' for '{displayName}'.");
            return Task.FromResult(destPath);
        }

        public async System.Threading.Tasks.Task<string> DownloadHelixSRAsync(string version, IProgress<double>? progress = null)
        {
            var cacheDir = GetHelixSRCachePath(version);
            if (IsHelixSRCached(version))
            {
                Log($"[HelixSRDownload] v{version} already cached at {cacheDir}");
                return cacheDir;
            }
            string? downloadUrl = _helixSRCache.Releases.FirstOrDefault(r => string.Equals(r.Version, version, StringComparison.OrdinalIgnoreCase))?.DownloadUrl;
            string? releaseJson = null;
            if (string.IsNullOrEmpty(downloadUrl))
            {
                var resolved = await _source.ResolveReleaseAssetAsync(
                    _session.Config.HelixSR, version, new[] { "v", "" },
                    ReleaseAssetSelector.HelixZip, "HelixSRDownload");
                downloadUrl = resolved.Url;
                releaseJson = resolved.Json;
            }
            if (string.IsNullOrEmpty(downloadUrl)) throw new VersionUnavailableException(version, "Could not find HelixSR download URL for this version.");
            Directory.CreateDirectory(cacheDir);
            var tempFile = Path.Combine(Path.GetTempPath(), $"helixsr_{SanitizeCacheSegment(version)}_{Guid.NewGuid():N}.zip");
            try
            {
                await _downloader.DownloadAsync(new DownloadRequest(downloadUrl, tempFile, "HelixSRDownload")
                {
                    ReleaseJson = releaseJson,
                    Progress = progress,
                });
                if (Directory.Exists(cacheDir)) { foreach (var f in Directory.GetFiles(cacheDir, "*", SearchOption.AllDirectories)) try { File.Delete(f); } catch { } foreach (var d in Directory.GetDirectories(cacheDir)) try { Directory.Delete(d, true); } catch { } }
                _extractor.ExtractZipSafely(tempFile, cacheDir);
                _session.LocalVersions.HelixSRVersion = version;
                SaveLocalVersions();
                return cacheDir;
            }
            finally { try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { } }
        }

        private void LoadRenodxCache() => _catalog.LoadRenodxCache();

        private void SaveRenodxCache() => _catalog.SaveRenodxCache();
    }
}
