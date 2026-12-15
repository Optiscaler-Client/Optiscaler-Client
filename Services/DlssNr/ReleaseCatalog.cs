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
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using static OptiscalerClient.Helpers.HttpRetryHelper;

namespace OptiscalerClient.Services.DlssNr;

/// <summary>
/// One GitHub Releases listing/download-cache workflow shared by the DLSS-NR family. Cache state
/// is keyed by the cache file path and shared across service instances, preserving the original
/// "constructing another service doesn't hit the API again" behavior.
/// </summary>
public sealed class ReleaseCatalog : IReleaseCatalog
{
    private sealed class CacheState
    {
        internal readonly object Sync = new();
        internal List<DlssNrOnAmdRelease>? Releases;
        internal DateTime LastUpdated = DateTime.MinValue;
        internal bool LoadedFromDisk;
    }

    private static readonly ConcurrentDictionary<string, CacheState> States = new(StringComparer.Ordinal);

    private readonly IReleaseAssetPolicy _policy;
    private readonly Func<HttpClient> _httpClient;
    private readonly IDiagnosticSink _log;
    private readonly string _cacheFile;
    private readonly CacheState _state;

    public ReleaseCatalog(IReleaseAssetPolicy policy, Func<HttpClient> httpClient, IDiagnosticSink log, string cacheFile)
    {
        _policy = policy ?? throw new ArgumentNullException(nameof(policy));
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _log = log ?? NullDiagnosticSink.Instance;
        _cacheFile = cacheFile;
        _state = States.GetOrAdd(cacheFile, _ => new CacheState());
    }

    public async Task<List<DlssNrOnAmdRelease>> GetReleasesAsync(bool forceRefresh = false)
    {
        EnsureLoadedFromDisk();

        if (!forceRefresh)
        {
            lock (_state.Sync)
            {
                if (_state.Releases != null && DateTime.UtcNow - _state.LastUpdated < _policy.CacheTtl)
                    return _state.Releases;
            }
        }

        var releases = new List<DlssNrOnAmdRelease>();
        try
        {
            var url = $"https://api.github.com/repos/{_policy.Owner}/{_policy.Repo}/releases?per_page=30";
            var response = await GetWithRetryAsync(_httpClient, url);
            _log.Log($"[{_policy.Label}] GET {url} -> HTTP {(int)response.StatusCode}");
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array)
            {
                lock (_state.Sync)
                    return _policy.PreferCacheOnEmptyResponse ? (_state.Releases ?? releases) : releases;
            }

            releases = ParseReleases(json, _policy);
            _log.Log($"[{_policy.Label}] {_policy.Owner}/{_policy.Repo} -> {releases.Count} usable release(s)");

            lock (_state.Sync)
            {
                // The Windows service used to keep the last good list on an empty response; the
                // other two replaced it. The policy preserves that choice.
                if (releases.Count > 0 || !_policy.PreferCacheOnEmptyResponse)
                    _state.Releases = releases;

                if (releases.Count > 0)
                {
                    _state.LastUpdated = DateTime.UtcNow;
                    try
                    {
                        var cache = new DlssNrOnAmdReleasesCache
                        {
                            LastUpdated = _state.LastUpdated,
                            Releases = releases
                        };
                        File.WriteAllText(_cacheFile,
                            JsonSerializer.Serialize(cache, OptimizerContext.Default.DlssNrOnAmdReleasesCache));
                    }
                    catch (Exception ex)
                    {
                        _log.Log($"[{_policy.Label}] Failed to save releases cache: {ex.Message}");
                    }
                }
            }
            return releases;
        }
        catch (Exception ex)
        {
            _log.Log($"[{_policy.Label}] Release listing failed: {ex.Message}");
            lock (_state.Sync)
                return _state.Releases ?? releases;
        }
    }

    private void EnsureLoadedFromDisk()
    {
        lock (_state.Sync)
        {
            if (_state.LoadedFromDisk) return;
            _state.LoadedFromDisk = true;
            try
            {
                if (!File.Exists(_cacheFile)) return;
                var loaded = JsonSerializer.Deserialize(
                    File.ReadAllText(_cacheFile), OptimizerContext.Default.DlssNrOnAmdReleasesCache);
                if (loaded != null && loaded.Releases.Count > 0)
                {
                    _state.Releases = loaded.Releases;
                    _state.LastUpdated = loaded.LastUpdated;
                    _log.Log($"[{_policy.Label}] Loaded {loaded.Releases.Count} release(s) from local cache (last updated: {loaded.LastUpdated}).");
                }
            }
            catch (Exception ex)
            {
                _log.Log($"[{_policy.Label}] Failed to load releases cache: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Pure GitHub-response parsing: each policy selects its own asset and checksum, while the
    /// ordering, tag/asset metadata and skip rules stay identical to the original service code.
    /// </summary>
    public static List<DlssNrOnAmdRelease> ParseReleases(string json, IReleaseAssetPolicy policy)
    {
        var releases = new List<DlssNrOnAmdRelease>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return releases;

        foreach (var element in doc.RootElement.EnumerateArray())
        {
            if (policy.TrySelectRelease(element, out var release) && release != null)
                releases.Add(release);
        }
        return releases;
    }
}
