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
using System.Text.Json;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using static OptiscalerClient.Services.Components.ComponentState;

namespace OptiscalerClient.Services.Components;

/// <summary>
/// All persistent release metadata and the in-memory version lists derived from it. OptiScaler
/// and Extras keep their bespoke cache documents; every other component uses the shared
/// <see cref="IReleaseCatalogCache{T}"/> implementation.
/// </summary>
public sealed class ComponentReleaseCatalog : ComponentCollaborator
{
    public ComponentReleaseCatalog(ComponentSession session, ComponentServiceDependencies dependencies)
        : base(session, dependencies)
    {
        OptiPatcher = new ReleaseCatalogCache<OptiPatcherReleaseEntry>(
            _optiPatcherCache, Path.Combine(_baseDir, "optipatcher_cache.json"),
            "OptiPatcherCache", RebuildInMemoryOptiPatcherCache, _diagnostics);
        XeFGUnlock = new ReleaseCatalogCache<XeFGUnlockReleaseEntry>(
            _xeFGUnlockCache, Path.Combine(_baseDir, "xefgunlock_cache.json"),
            "XeFGUnlockCache", RebuildInMemoryXeFGUnlockCache, _diagnostics);
        Fakenvapi = new ReleaseCatalogCache<FakenvapiReleaseEntry>(
            _fakenvapiCache, Path.Combine(_baseDir, "fakenvapi_cache.json"),
            "FakenvapiCache", RebuildInMemoryFakenvapiCache, _diagnostics);
        HelixSR = new ReleaseCatalogCache<HelixSRReleaseEntry>(
            _helixSRCache, Path.Combine(_baseDir, "helixsr_cache.json"),
            "HelixSRCache", RebuildInMemoryHelixSRCache, _diagnostics);
        DlssEnablerMirror = new ReleaseCatalogCache<DlssEnablerMirrorReleaseEntry>(
            _dlssEnablerMirrorCache, Path.Combine(_baseDir, "dlss_enabler_mirror_cache.json"),
            "DlssEnablerMirrorCache", RebuildInMemoryDlssEnablerMirrorCache, _diagnostics);
        Streamline = new ReleaseCatalogCache<StreamlineReleaseEntry>(
            _streamlineReleasesCache, Path.Combine(_baseDir, "streamline_releases_cache.json"),
            "StreamlineCache", RebuildInMemoryStreamlineCache, _diagnostics);
    }

    public IReleaseCatalogCache<OptiPatcherReleaseEntry> OptiPatcher { get; }
    public IReleaseCatalogCache<XeFGUnlockReleaseEntry> XeFGUnlock { get; }
    public IReleaseCatalogCache<FakenvapiReleaseEntry> Fakenvapi { get; }
    public IReleaseCatalogCache<HelixSRReleaseEntry> HelixSR { get; }
    public IReleaseCatalogCache<DlssEnablerMirrorReleaseEntry> DlssEnablerMirror { get; }
    public IReleaseCatalogCache<StreamlineReleaseEntry> Streamline { get; }

    /// <summary>Loads every cache in the original order, once per process.</summary>
    public void LoadAll()
    {
        LoadReleasesCache();
        LoadExtrasCache();
        OptiPatcher.Load();
        XeFGUnlock.Load();
        Fakenvapi.Load();
        HelixSR.Load();
        DlssEnablerMirror.Load();
        Streamline.Load();
        LoadRenodxCache();
    }

    /// <summary>Rebuilds all in-memory lists from cache, e.g. after a failed API batch.</summary>
    public void RebuildAll()
    {
        RebuildInMemoryCacheFromReleases();
        RebuildInMemoryExtrasCache();
        RebuildInMemoryOptiPatcherCache();
        RebuildInMemoryFakenvapiCache();
        RebuildInMemoryDlssEnablerMirrorCache();
        RebuildInMemoryStreamlineCache();
    }

        public void LoadReleasesCache()
        {
            // Only load once per process (static field)
            if (_releasesCache.Releases.Count > 0) return;
            if (!File.Exists(_releasesCacheFile)) return;
            try
            {
                var json = File.ReadAllText(_releasesCacheFile);
                var loaded = JsonSerializer.Deserialize(json, OptimizerContext.Default.OptiScalerReleasesCache);
                if (loaded != null)
                {
                    _releasesCache = loaded;
                    RebuildInMemoryCacheFromReleases();
                    Log($"[ReleasesCache] Loaded {_releasesCache.Releases.Count} entries from local cache (last updated: {_releasesCache.LastUpdated})");
                }
            }
            catch (Exception ex)
            {
                Log($"[ReleasesCache] Failed to load: {ex.Message}");
            }
        }

        public void SaveReleasesCache()
        {
            try
            {
                var json = JsonSerializer.Serialize(_releasesCache, OptimizerContext.Default.OptiScalerReleasesCache);
                File.WriteAllText(_releasesCacheFile, json);
            }
            catch (Exception ex)
            {
                Log($"[ReleasesCache] Failed to save: {ex.Message}");
            }
        }


        public void LoadExtrasCache()
        {
            if (_extrasCache.Releases.Count > 0) return;
            var file = Path.Combine(_baseDir, "extras_cache.json");
            if (!File.Exists(file)) return;
            try
            {
                var json = File.ReadAllText(file);
                var loaded = JsonSerializer.Deserialize(json, OptimizerContext.Default.ExtrasReleasesCache);
                if (loaded != null)
                {
                    _extrasCache = loaded;
                    RebuildInMemoryExtrasCache();
                    Log($"[ExtrasCache] Loaded {_extrasCache.Releases.Count} entries from local cache.");
                }
            }
            catch (Exception ex)
            {
                Log($"[ExtrasCache] Failed to load: {ex.Message}");
            }
        }

        public void SaveExtrasCache()
        {
            try
            {
                var file = Path.Combine(_baseDir, "extras_cache.json");
                var json = JsonSerializer.Serialize(_extrasCache, OptimizerContext.Default.ExtrasReleasesCache);
                File.WriteAllText(file, json);
                Log($"[ExtrasCache] Saved {_extrasCache.Releases.Count} entries to {file}.");
            }
            catch (Exception ex)
            {
                Log($"[ExtrasCache] Failed to save: {ex.Message}");
            }
        }


        public void MergeExtrasReleases(System.Collections.Generic.List<ExtrasReleaseEntry> fetched)
        {
            if (fetched.Count == 0) return;

            var existing = new System.Collections.Generic.HashSet<string>(
                _extrasCache.Releases.Select(r => r.Version), StringComparer.OrdinalIgnoreCase);
            foreach (var e in _extrasCache.Releases) e.IsLatest = false;
            foreach (var entry in fetched)
            {
                if (!existing.Contains(entry.Version))
                    _extrasCache.Releases.Add(entry);
                else
                {
                    var ex = _extrasCache.Releases.FirstOrDefault(
                        r => string.Equals(r.Version, entry.Version, StringComparison.OrdinalIgnoreCase));
                    if (ex != null)
                    {
                        if (string.IsNullOrEmpty(ex.DownloadUrl)) ex.DownloadUrl = entry.DownloadUrl;
                        ex.IsLatest = entry.IsLatest;
                        // Was never refreshed here before — an entry cached with the wrong Variant
                        // (e.g. from before the FP8 repo/forcedVariant split existed) stayed wrong
                        // forever, permanently hiding it from the FP8 tab's filter no matter how
                        // many times the app re-fetched a correct Variant for it.
                        ex.Variant = entry.Variant;
                    }
                }
            }
            _extrasCache.LastUpdated = DateTime.Now;
            SaveExtrasCache();
            RebuildInMemoryExtrasCache();
        }


        public void RebuildInMemoryExtrasCache()
        {
            if (_extrasCache.Releases == null || _extrasCache.Releases.Count == 0)
            {
                _cachedExtrasVersions = new System.Collections.Generic.List<string>();
                return;
            }

            _cachedExtrasVersions = _extrasCache.Releases
                .SelectMany(r => r.Variant == Fsr4DllVariant.Fp8 && ParseVersionForSort(r.Version) >= FirstSdkInt8Upscaler
                    ? new[] { r.Version, r.Version + SdkInt8Suffix }
                    : new[] { r.Version })
                .Distinct()
                .OrderByDescending(ParseVersionForSort)
                .ThenByDescending(v => ParseVersionLetterSuffixValue(Fsr4VariantHelper.GetExtrasSourceTag(v)))
                .ThenByDescending(v => ParseVersionSuffixValue(Fsr4VariantHelper.GetExtrasSourceTag(v)))
                .ThenByDescending(v => v, StringComparer.OrdinalIgnoreCase)
                .ToList();
            // Trust the version-sorted list, not each release's IsLatest flag: GitHub's releases API
            // orders by created_at, which the Extras repo sets identically on every release (they were
            // all created in one batch and only differ by published_at), so array order != recency.
            _cachedLatestExtrasVersion = _cachedExtrasVersions.FirstOrDefault();
            Log($"[ExtrasCache] Rebuilt in-memory: {_cachedExtrasVersions.Count} version(s), latest={_cachedLatestExtrasVersion}");
        }


        public void MergeIntoReleasesCache(System.Collections.Generic.IEnumerable<OptiScalerReleaseEntry> newEntries)
        {
            var existingVersions = new System.Collections.Generic.HashSet<string>(
                _releasesCache.Releases.Select(r => r.Version),
                StringComparer.OrdinalIgnoreCase);

            // Only reset a channel that was actually fetched. This keeps a cached Nightly
            // selectable if GitHub temporarily fails for that one repository.
            bool hasStableEntries = newEntries.Any(r => !r.IsBeta && !r.IsNightly);
            bool hasBetaEntries = newEntries.Any(r => r.IsBeta && !r.IsNightly);
            bool hasNightlyEntries = newEntries.Any(r => r.IsNightly);
            foreach (var existing in _releasesCache.Releases)
            {
                if (hasStableEntries) existing.IsLatestStable = false;
                if (hasBetaEntries) existing.IsLatestBeta = false;
                if (hasNightlyEntries) existing.IsLatestNightly = false;
            }

            foreach (var entry in newEntries)
            {
                if (!existingVersions.Contains(entry.Version))
                {
                    _releasesCache.Releases.Add(entry);
                    existingVersions.Add(entry.Version);
                }
                else
                {
                    // Update download URL and flags for existing entry if missing
                    var existing = _releasesCache.Releases.FirstOrDefault(
                        r => string.Equals(r.Version, entry.Version, StringComparison.OrdinalIgnoreCase));
                    if (existing != null)
                    {
                        if (string.IsNullOrEmpty(existing.DownloadUrl))
                            existing.DownloadUrl = entry.DownloadUrl;
                        existing.IsLatestStable = entry.IsLatestStable;
                        existing.IsLatestBeta = entry.IsLatestBeta;
                        existing.IsLatestNightly = entry.IsLatestNightly;
                        existing.IsBeta = entry.IsBeta;
                        existing.IsNightly = entry.IsNightly;
                    }
                }
            }

            _releasesCache.LastUpdated = DateTime.Now;
        }


        public static Version ParseVersionForSort(string v)
        {
            if (string.IsNullOrEmpty(v)) return new Version(0, 0);
            var match = System.Text.RegularExpressions.Regex.Match(v, @"\d+(?:\.\d+)*");
            if (match.Success && Version.TryParse(match.Value, out var parsed)) return parsed;
            return new Version(0, 0);
        }

        /// <summary>
        /// Trailing hotfix letter directly appended to the numeric version (e.g. "4.1.1b" → 'b', "4.0.2c" → 'c')
        /// used as a tiebreaker after ParseVersionForSort, since that strips letters and ties "4.1.1"/"4.1.1b"
        /// together otherwise. Must run before ParseVersionSuffixValue: a bare "4.1.1" has no letter (0) but
        /// would otherwise win on ParseVersionSuffixValue's trailing-digit match against its own version number.
        /// </summary>
        public static int ParseVersionLetterSuffixValue(string v)
        {
            var match = System.Text.RegularExpressions.Regex.Match(v, @"\d[a-zA-Z]$");
            if (match.Success) return char.ToLowerInvariant(v[^1]) - 'a' + 1;
            return 0;
        }

        /// <summary>Trailing numeric suffix (e.g. build/patch number) used as a tiebreaker after ParseVersionForSort.</summary>
        public static int ParseVersionSuffixValue(string v)
        {
            var match = System.Text.RegularExpressions.Regex.Match(v, @"\d+$");
            if (match.Success && int.TryParse(match.Value, out int val)) return val;
            return 0;
        }

        public void RebuildInMemoryCacheFromReleases()
        {
            if (_releasesCache.Releases.Count == 0) return;

            var all = _releasesCache.Releases;

            var stablesList = all.Where(r => !r.IsBeta && !r.IsNightly)
                                 .OrderByDescending(r => ParseVersionForSort(r.Version))
                                 .ThenByDescending(r => ParseVersionLetterSuffixValue(r.Version))
                                 .ThenByDescending(r => ParseVersionSuffixValue(r.Version))
                                 .ThenByDescending(r => r.Version, StringComparer.OrdinalIgnoreCase)
                                 .ToList();

            var betasList = all.Where(r => r.IsBeta && !r.IsNightly)
                               .OrderByDescending(r => ParseVersionForSort(r.Version))
                               .ThenByDescending(r => ParseVersionLetterSuffixValue(r.Version))
                               .ThenByDescending(r => ParseVersionSuffixValue(r.Version))
                               .ThenByDescending(r => r.Version, StringComparer.OrdinalIgnoreCase)
                               .ToList();

            _cachedBetaVersions = new System.Collections.Generic.HashSet<string>(
                betasList.Select(r => r.Version), StringComparer.OrdinalIgnoreCase);
            var nightlyList = all.Where(r => r.IsNightly)
                                 .OrderByDescending(r => r.Version, Helpers.VersionComparer.Instance)
                                 .ToList();
            _cachedNightlyVersions = new System.Collections.Generic.HashSet<string>(
                nightlyList.Select(r => r.Version), StringComparer.OrdinalIgnoreCase);

            _cachedLatestBetaVersion = all.FirstOrDefault(r => r.IsLatestBeta)?.Version
                ?? betasList.FirstOrDefault()?.Version;

            _cachedLatestStableVersion = all.FirstOrDefault(r => r.IsLatestStable)?.Version
                ?? stablesList.FirstOrDefault()?.Version;
            _cachedLatestNightlyVersion = all.FirstOrDefault(r => r.IsLatestNightly)?.Version
                ?? nightlyList.FirstOrDefault()?.Version;

            // Stable versions first, then betas, then daily Nightly builds.
            var merged = new System.Collections.Generic.List<string>();
            merged.AddRange(stablesList.Select(r => r.Version));
            merged.AddRange(betasList.Select(r => r.Version));
            merged.AddRange(nightlyList.Select(r => r.Version));

            if (merged.Count > 0)
                _cachedOptiScalerVersions = merged.Distinct().ToList();

            Log($"[ReleasesCache] Rebuilt in-memory cache: {stablesList.Count} stable + {betasList.Count} beta + {nightlyList.Count} nightly versions");
        }


        public void RebuildInMemoryOptiPatcherCache()
        {
            if (_optiPatcherCache.Releases == null || _optiPatcherCache.Releases.Count == 0)
            {
                _cachedOptiPatcherVersions = new System.Collections.Generic.List<string>();
                return;
            }
            _cachedLatestOptiPatcherVersion = _optiPatcherCache.Releases.FirstOrDefault(r => r.IsLatest)?.Version
                ?? _optiPatcherCache.Releases.FirstOrDefault()?.Version;
            _cachedOptiPatcherVersions = _optiPatcherCache.Releases
                .Select(r => r.Version)
                .Distinct()
                // "rolling" is a continuously-updated build, not a dated release — always keep it first.
                .OrderByDescending(v => string.Equals(v, "rolling", StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(ParseVersionForSort)
                .ThenByDescending(ParseVersionLetterSuffixValue)
                .ThenByDescending(ParseVersionSuffixValue)
                .ThenByDescending(v => v, StringComparer.OrdinalIgnoreCase)
                .ToList();
            Log($"[OptiPatcherCache] Rebuilt in-memory: {_cachedOptiPatcherVersions.Count} version(s), latest={_cachedLatestOptiPatcherVersion}");
        }


        public void RebuildInMemoryXeFGUnlockCache()
        {
            _cachedLatestXeFGUnlockVersion = _xeFGUnlockCache.Releases.FirstOrDefault(r => r.IsLatest)?.Version
                ?? _xeFGUnlockCache.Releases.FirstOrDefault()?.Version;
            Log($"[XeFGUnlockCache] Rebuilt in-memory: latest={_cachedLatestXeFGUnlockVersion}");
        }


        public void RebuildInMemoryFakenvapiCache()
        {
            if (_fakenvapiCache.Releases == null || _fakenvapiCache.Releases.Count == 0)
            {
                _cachedFakenvapiVersions = new System.Collections.Generic.List<string>();
                return;
            }
            _cachedLatestFakenvapiVersion = _fakenvapiCache.Releases.FirstOrDefault(r => r.IsLatest)?.Version
                ?? _fakenvapiCache.Releases.FirstOrDefault()?.Version;

            static Version parseFakenvapiVer(string v)
            {
                var clean = v.TrimStart('v');
                var dash = clean.IndexOf('-');
                if (dash >= 0) clean = clean[..dash];
                return Version.TryParse(clean, out var p) ? p : new Version(0, 0);
            }

            _cachedFakenvapiVersions = _fakenvapiCache.Releases
                .Select(r => r.Version)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(v => parseFakenvapiVer(v))
                .ThenByDescending(v => v, StringComparer.OrdinalIgnoreCase)
                .ToList();
            Log($"[FakenvapiCache] Rebuilt in-memory: {_cachedFakenvapiVersions.Count} version(s), latest={_cachedLatestFakenvapiVersion}");
        }


        public void RebuildInMemoryHelixSRCache()
        {
            if (_helixSRCache.Releases == null || _helixSRCache.Releases.Count == 0)
            {
                _cachedHelixSRVersions = new System.Collections.Generic.List<string>();
                _cachedLatestHelixSRVersion = null;
                return;
            }
            _cachedLatestHelixSRVersion = _helixSRCache.Releases.FirstOrDefault(r => r.IsLatest)?.Version
                ?? _helixSRCache.Releases.FirstOrDefault()?.Version;

            static Version parseHelixVer(string v)
            {
                var clean = v.TrimStart('v');
                var dash = clean.IndexOf('-');
                if (dash >= 0) clean = clean[..dash];
                var plus = clean.IndexOf('+');
                if (plus >= 0) clean = clean[..plus];
                return Version.TryParse(clean, out var p) ? p : new Version(0, 0);
            }

            _cachedHelixSRVersions = _helixSRCache.Releases
                .Select(r => r.Version)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(v => parseHelixVer(v))
                .ThenByDescending(v => v, StringComparer.OrdinalIgnoreCase)
                .ToList();
            Log($"[HelixSRCache] Rebuilt in-memory: {_cachedHelixSRVersions.Count} version(s), latest={_cachedLatestHelixSRVersion}");
        }

        public void MergeHelixSRReleases(System.Collections.Generic.List<HelixSRReleaseEntry> newReleases)
        {
            if (newReleases == null || newReleases.Count == 0) return;
            var existing = new System.Collections.Generic.HashSet<string>(_helixSRCache.Releases.Select(r => r.Version), StringComparer.OrdinalIgnoreCase);
            foreach (var e in _helixSRCache.Releases) e.IsLatest = false;
            foreach (var entry in newReleases)
            {
                if (!existing.Contains(entry.Version))
                    _helixSRCache.Releases.Add(entry);
                else
                {
                    var ex = _helixSRCache.Releases.FirstOrDefault(r => string.Equals(r.Version, entry.Version, StringComparison.OrdinalIgnoreCase));
                    if (ex != null)
                    {
                        if (string.IsNullOrEmpty(ex.DownloadUrl)) ex.DownloadUrl = entry.DownloadUrl;
                        ex.IsLatest = entry.IsLatest;
                    }
                }
            }
            _helixSRCache.LastUpdated = DateTime.Now;
            HelixSR.Save();
            RebuildInMemoryHelixSRCache();
        }


        public void RebuildInMemoryDlssEnablerMirrorCache()
        {
            if (_dlssEnablerMirrorCache.Releases == null || _dlssEnablerMirrorCache.Releases.Count == 0)
            {
                _cachedDlssEnablerMirrorVersions = new System.Collections.Generic.List<string>();
                return;
            }
            _cachedLatestDlssEnablerMirrorVersion = _dlssEnablerMirrorCache.Releases.FirstOrDefault(r => r.IsLatest)?.Version
                ?? _dlssEnablerMirrorCache.Releases.FirstOrDefault()?.Version;

            _cachedDlssEnablerMirrorVersions = _dlssEnablerMirrorCache.Releases
                .Select(r => r.Version)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(ParseVersionForSort)
                .ThenByDescending(v => v, StringComparer.OrdinalIgnoreCase)
                .ToList();
            Log($"[DlssEnablerMirrorCache] Rebuilt in-memory: {_cachedDlssEnablerMirrorVersions.Count} version(s), latest={_cachedLatestDlssEnablerMirrorVersion}");
        }


        public void MergeStreamlineReleases(System.Collections.Generic.List<StreamlineReleaseEntry> fetched)
        {
            if (fetched.Count == 0) return;

            var existing = new System.Collections.Generic.HashSet<string>(
                _streamlineReleasesCache.Releases.Select(r => r.Version), StringComparer.OrdinalIgnoreCase);
            foreach (var e in _streamlineReleasesCache.Releases) e.IsLatest = false;
            foreach (var entry in fetched)
            {
                if (!existing.Contains(entry.Version))
                    _streamlineReleasesCache.Releases.Add(entry);
                else
                {
                    var ex = _streamlineReleasesCache.Releases.FirstOrDefault(
                        r => string.Equals(r.Version, entry.Version, StringComparison.OrdinalIgnoreCase));
                    if (ex != null)
                    {
                        if (string.IsNullOrEmpty(ex.DownloadUrl)) ex.DownloadUrl = entry.DownloadUrl;
                        ex.IsLatest = entry.IsLatest;
                    }
                }
            }
            _streamlineReleasesCache.LastUpdated = DateTime.Now;
            Streamline.Save();
            RebuildInMemoryStreamlineCache();
        }

        public void RebuildInMemoryStreamlineCache()
        {
            if (_streamlineReleasesCache.Releases == null || _streamlineReleasesCache.Releases.Count == 0)
            {
                _cachedStreamlineVersions = new System.Collections.Generic.List<string>();
                return;
            }
            _cachedLatestStreamlineVersion = _streamlineReleasesCache.Releases.FirstOrDefault(r => r.IsLatest)?.Version
                ?? _streamlineReleasesCache.Releases.FirstOrDefault()?.Version;

            _cachedStreamlineVersions = _streamlineReleasesCache.Releases
                .Select(r => r.Version)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(ParseVersionForSort)
                .ThenByDescending(v => v, StringComparer.OrdinalIgnoreCase)
                .ToList();
            Log($"[StreamlineCache] Rebuilt in-memory: {_cachedStreamlineVersions.Count} version(s), latest={_cachedLatestStreamlineVersion}");
        }


        public void LoadRenodxCache()
        {
            // Same "already loaded, skip" guard every other cache in this file uses (see
            // LoadFakenvapiCache) — without it, every `new ComponentManagementService()` (there are
            // many, all over the app) would unconditionally re-read the file into this *static*
            // field, and one constructed concurrently with an install could clobber an addon that
            // RegisterRenodxCacheEntry had just added in memory but not yet flushed to disk,
            // silently losing it (reported: RenoDX addon downloaded successfully but didn't show up
            // in Local Versions until the window was closed and reopened).
            if (_renodxCache.Entries.Count > 0) return;
            try
            {
                if (File.Exists(Session.RenodxCacheFile))
                {
                    var json = File.ReadAllText(Session.RenodxCacheFile);
                    _renodxCache = JsonSerializer.Deserialize(json, OptimizerContext.Default.RenodxCache) ?? new();
                }
            }
            catch (Exception ex)
            {
                Log($"[Renodx] Failed to load local cache: {ex.Message}");
            }
        }

        public void SaveRenodxCache()
        {
            try
            {
                var json = JsonSerializer.Serialize(_renodxCache, OptimizerContext.Default.RenodxCache);
                File.WriteAllText(Session.RenodxCacheFile, json);
            }
            catch (Exception ex)
            {
                Log($"[Renodx] Failed to save local cache: {ex.Message}");
            }
        }
}
