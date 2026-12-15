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
using System.Linq;
using System.Threading.Tasks;
using OptiscalerClient.Models;
using static OptiscalerClient.Services.Components.ComponentState;

namespace OptiscalerClient.Services.Components;

/// <summary>
/// The startup release check. Cooldown, staggered fetches, cache merges and status flags were
/// previously embedded in the facade; the facade now only forwards to this coordinator.
/// </summary>
public sealed class ComponentUpdateCoordinator : ComponentCollaborator, IComponentUpdateCoordinator
{
    private readonly IGitHubReleaseSource _source;
    private readonly ComponentReleaseCatalog _catalog;
    private readonly IFsr4VariantPolicy _policy;

    public ComponentUpdateCoordinator(
        ComponentSession session, ComponentServiceDependencies dependencies,
        IGitHubReleaseSource source, ComponentReleaseCatalog catalog, IFsr4VariantPolicy policy)
        : base(session, dependencies)
    {
        _source = source;
        _catalog = catalog;
        _policy = policy;
    }

    private System.Collections.Generic.List<string> AvailableOptiScalerVersions
    {
        get
        {
            var baseList = _cachedOptiScalerVersions ?? new System.Collections.Generic.List<string>();
            var custom = _config.CustomOptiScalerVersions;
            if (custom.Count == 0) return baseList;
            var merged = new System.Collections.Generic.List<string>(baseList);
            foreach (var cv in custom)
                if (!merged.Contains(cv, StringComparer.OrdinalIgnoreCase))
                    merged.Add(cv);
            return merged;
        }
    }

        public async Task CheckForUpdatesAsync()
        {
            await _checkSemaphore.WaitAsync();
            try
            {
            Session.LastError = null;
            try
            {
                // To avoid spamming GitHub API (rate limits), only check every 15 minutes max.
                // _lastApiCheckTime covers in-session deduplication; _config.LastApiCheckTime
                // persists across restarts so the cooldown survives app close/reopen.
                var lastCheck = _config.LastApiCheckTime.HasValue && _config.LastApiCheckTime.Value > _lastApiCheckTime
                    ? _config.LastApiCheckTime.Value
                    : _lastApiCheckTime;

                // A client updated with the Nightly channel may already have a valid Stable/Beta
                // cache. Fetch once immediately in that case instead of making users wait for
                // the normal 15-minute cooldown before the new tab receives entries. Same idea for
                // a cache holding a release mistagged with the wrong Fsr4DllVariant (see the merge
                // fix in this same file — an entry cached before that fix stays wrong until this
                // check forces one bypass to re-fetch and correct it).
                if ((_cachedOptiScalerVersions == null || _cachedOptiScalerVersions.Count == 0) ||
                    _cachedNightlyVersions.Count == 0 ||
                    _policy.HasMistaggedVariant() ||
                    _policy.IsMissingVariant() ||
                    (DateTime.Now - lastCheck).TotalMinutes > 15)
                {
                    Log($"[ComponentCheck] Fetching updates from GitHub API (last check: {(DateTime.Now - lastCheck).ToString(@"hh\:mm\:ss")} ago)");

                    // Record the attempt time BEFORE making any calls so the cooldown
                    // persists even when all requests fail with 403.
                    _lastApiCheckTime = DateTime.Now;
                    _config.LastApiCheckTime = DateTime.Now;
                    Session.SaveConfiguration();

                    try
                    {
                        // Stagger requests by 150 ms each to avoid triggering GitHub's burst
                        // detection while keeping the UI responsive.
                        var optiVersionsTask = _source.FetchOptiScalerReleasesSafelyAsync(_config.OptiScaler, isBeta: false);
                        await Task.Delay(150);
                        var optiBetasTask = _source.FetchOptiScalerReleasesSafelyAsync(_config.OptiScalerBetas, isBeta: true);
                        await Task.Delay(150);
                        var optiNightlyTask = _source.FetchOptiScalerReleasesSafelyAsync(_config.OptiScalerNightly, isBeta: false, isNightly: true);
                        await Task.Delay(150);
                        var fakeTask = _source.FetchFakenvapiReleasesAsync(_config.Fakenvapi);
                        await Task.Delay(150);
                        var helixTask = _source.FetchHelixSRReleasesAsync(_config.HelixSR);
                        await Task.Delay(150);
                        var extrasTask = _source.FetchExtrasReleasesAsync(_config.OptiScalerExtras, "ExtrasVersions", null);
                        await Task.Delay(150);
                        var extrasFp8Task = _source.FetchExtrasReleasesAsync(_config.OptiScalerExtrasFp8, "ExtrasFp8Versions", Fsr4DllVariant.Fp8);
                        await Task.Delay(150);
                        var optiPatcherTask = _source.FetchOptiPatcherReleasesAsync(_config.OptiPatcher);
                        await Task.Delay(150);
                        var dlssEnablerMirrorTask = _source.FetchDlssEnablerMirrorReleasesAsync(_config.DlssEnablerMirror);
                        await Task.Delay(150);
                        var streamlineTask = _source.FetchStreamlineReleasesAsync(_config.Streamline);
                        await Task.Delay(150);
                        var xeFGUnlockTask = _source.FetchXeFGUnlockReleasesAsync(_config.XeFGUnlock);

                        await Task.WhenAll(optiVersionsTask, optiBetasTask, optiNightlyTask, fakeTask, helixTask, extrasTask, extrasFp8Task, optiPatcherTask, dlssEnablerMirrorTask, streamlineTask, xeFGUnlockTask);

                        var stableEntries = await optiVersionsTask;
                        var betaEntries = await optiBetasTask;
                        var nightlyEntries = await optiNightlyTask;
                        var allNewEntries = stableEntries.Concat(betaEntries).Concat(nightlyEntries).ToList();

                        if (allNewEntries.Count > 0)
                        {
                            _catalog.MergeIntoReleasesCache(allNewEntries);
                            _catalog.SaveReleasesCache();
                            _catalog.RebuildInMemoryCacheFromReleases();
                        }

                        _catalog.MergeExtrasReleases((await extrasTask).Concat(await extrasFp8Task).ToList());

                        _catalog.Fakenvapi.Merge(await fakeTask);
                        _catalog.MergeHelixSRReleases(await helixTask);
                        _cachedFakenvapiVersion = _cachedLatestFakenvapiVersion ?? _cachedFakenvapiVersion;

                        _catalog.OptiPatcher.Merge(await optiPatcherTask);

                        _catalog.XeFGUnlock.Merge(await xeFGUnlockTask);

                        var newDlssEnablerMirror = await dlssEnablerMirrorTask;
                        if (newDlssEnablerMirror.Count > 0)
                        {
                            var existingMirror = new System.Collections.Generic.HashSet<string>(
                                _dlssEnablerMirrorCache.Releases.Select(r => r.Version), StringComparer.OrdinalIgnoreCase);
                            foreach (var e in _dlssEnablerMirrorCache.Releases) e.IsLatest = false;
                            foreach (var entry in newDlssEnablerMirror)
                            {
                                if (!existingMirror.Contains(entry.Version))
                                    _dlssEnablerMirrorCache.Releases.Add(entry);
                                else
                                {
                                    var ex = _dlssEnablerMirrorCache.Releases.FirstOrDefault(
                                        r => string.Equals(r.Version, entry.Version, StringComparison.OrdinalIgnoreCase));
                                    if (ex != null)
                                    {
                                        if (string.IsNullOrEmpty(ex.DownloadUrl)) ex.DownloadUrl = entry.DownloadUrl;
                                        ex.IsLatest = entry.IsLatest;
                                    }
                                }
                            }
                            _dlssEnablerMirrorCache.LastUpdated = DateTime.Now;
                            _catalog.DlssEnablerMirror.Save();
                            _catalog.RebuildInMemoryDlssEnablerMirrorCache();
                        }

                        _catalog.MergeStreamlineReleases(await streamlineTask);

                    }
                    catch (Exception apiEx)
                    {
                        // API failed — keep using whatever is already in the cache
                        Log($"[ComponentCheck] GitHub API call failed (will use local cache): {apiEx.Message}");
                        Session.LastError = apiEx;
                        // Still rebuild from cache in case it was just loaded
                        _catalog.RebuildInMemoryCacheFromReleases();
                        _catalog.RebuildInMemoryExtrasCache();
                        _catalog.RebuildInMemoryOptiPatcherCache();
                        _catalog.RebuildInMemoryFakenvapiCache();
                        _catalog.RebuildInMemoryDlssEnablerMirrorCache();
                        _catalog.RebuildInMemoryStreamlineCache();
                        // Rate limit must propagate so the UI can show a warning dialog
                        if (apiEx is GitHubRateLimitException) throw;
                    }
                }

                // Default to latest stable version from GitHub
                Session.RemoteVersions.OptiScalerVersion = _cachedLatestStableVersion ?? AvailableOptiScalerVersions.FirstOrDefault();
                Session.RemoteVersions.FakenvapiVersion = _cachedFakenvapiVersion;
                Session.RemoteVersions.NukemFGVersion = _cachedNukemFGVersion;

                // Check if updates are available
                Session.IsOptiScalerUpdateAvailable = IsUpdateAvailable(Session.LocalVersions.OptiScalerVersion, Session.RemoteVersions.OptiScalerVersion);
                Session.IsFakenvapiUpdateAvailable = IsUpdateAvailable(Session.LocalVersions.FakenvapiVersion, Session.RemoteVersions.FakenvapiVersion);
                Session.IsNukemFGUpdateAvailable = IsUpdateAvailable(Session.LocalVersions.NukemFGVersion, Session.RemoteVersions.NukemFGVersion);

                Log($"[ComponentUpdate] Status: Opti={Session.IsOptiScalerUpdateAvailable} (Local={Session.LocalVersions.OptiScalerVersion}, Remote={Session.RemoteVersions.OptiScalerVersion})");
                Log($"[ComponentUpdate] Status: Fake={Session.IsFakenvapiUpdateAvailable} (Local={Session.LocalVersions.FakenvapiVersion}, Remote={Session.RemoteVersions.FakenvapiVersion})");
                Log($"[ComponentUpdate] Status: Nukem={Session.IsNukemFGUpdateAvailable} (Local={Session.LocalVersions.NukemFGVersion}, Remote={Session.RemoteVersions.NukemFGVersion})");

                Session.RaiseStatusChanged();
            }
            catch (Exception ex)
            {
                Session.LastError = ex;
                throw;
            }
            }
            finally
            {
                _checkSemaphore.Release();
            }
        }

        public bool IsUpdateAvailable(string? localVersion, string? remoteVersion)
        {
            if (string.IsNullOrEmpty(remoteVersion))
                return false;

            if (string.IsNullOrEmpty(localVersion))
                return true;

            return localVersion != remoteVersion;
        }
}
