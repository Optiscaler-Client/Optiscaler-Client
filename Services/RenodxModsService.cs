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
using System.Threading.Tasks;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using static OptiscalerClient.Helpers.HttpRetryHelper;

namespace OptiscalerClient.Services
{
    /// <summary>
    /// Downloads, parses and caches the RenoDX project's "Mods" wiki page — a table listing every
    /// game with a RenoDX addon, and (when the maintainer publishes one) a "Snapshot" badge linking
    /// directly to the .addon64/.addon32 download. That link IS the machine-readable manifest this
    /// feature needs — no GitHub Releases API involved, and no fixed owner/repo: each maintainer
    /// hosts their own build (clshortfuse, mqhaji, steve161803, ...), confirmed 2026-09 via direct
    /// fetch of the page. Same lifecycle as CompatibilityListService: static in-memory cache + JSON
    /// on disk, 24h cooldown, background refresh that never throws into app startup.
    /// </summary>
    public class RenodxModsService
    {
        private readonly IDiagnosticSink _diagnostics = AppServices.Diagnostics;

        private const string RawMarkdownUrl = "https://raw.githubusercontent.com/wiki/clshortfuse/renodx/Mods.md";

        /// <summary>Human-facing wiki page — shown to the user when Auto couldn't resolve an addon
        /// automatically, so they can look it up and add it manually via Local Versions.</summary>
        public const string WikiUrl = "https://github.com/clshortfuse/renodx/wiki/Mods";

        private const int CooldownHours = 24;
        private const int CacheSchemaVersion = 1;

        private sealed class LookupSnapshot
        {
            public readonly RenodxModsCache Cache;
            public readonly Dictionary<string, RenodxModEntry> ByNormalizedName;
            public readonly List<(RenodxModEntry Entry, HashSet<string> Tokens)> TokenizedEntries;

            public LookupSnapshot(RenodxModsCache cache)
            {
                Cache = cache ?? new RenodxModsCache();
                var map = new Dictionary<string, RenodxModEntry>();
                var tokenized = new List<(RenodxModEntry, HashSet<string>)>();

                foreach (var entry in Cache.Entries)
                {
                    var key = GameNameMatcher.Normalize(entry.GameName);
                    if (key.Length == 0) continue;
                    if (!map.ContainsKey(key)) map[key] = entry;
                    tokenized.Add((entry, GameNameMatcher.Tokenize(entry.GameName)));
                }

                ByNormalizedName = map;
                TokenizedEntries = tokenized;
            }
        }

        private static volatile LookupSnapshot _snapshot = new(new RenodxModsCache());
        private static bool _loadedFromDisk;
        private static readonly object _lock = new();
        private static int _refreshInProgress;

        public static bool IsRefreshInProgress => System.Threading.Volatile.Read(ref _refreshInProgress) != 0;
        public static event EventHandler? RefreshCompleted;

        private readonly string _cacheFile;
        private readonly ComponentManagementService _componentService;

        public RenodxModsService(IDiagnosticSink? diagnostics = null)
        {
            _diagnostics = diagnostics ?? AppServices.Diagnostics;
            _cacheFile = Path.Combine(AppPaths.GetAppDataRoot(), "renodx_mods_cache.json");
            _componentService = AppServices.Components;

            lock (_lock)
            {
                if (!_loadedFromDisk)
                {
                    LoadCache();
                    _loadedFromDisk = true;
                }
            }
        }

        /// <summary>
        /// Looks up a game's RenoDX entry by name. Exact (normalized) match first, then the same
        /// fuzzy token-overlap matching CompatibilityListService uses (see GameNameMatcher) for
        /// near-identical names. Purely local — never touches the network.
        /// </summary>
        public bool TryGetForGame(string? gameName, out RenodxModEntry? entry)
        {
            entry = null;
            if (string.IsNullOrWhiteSpace(gameName)) return false;

            var snap = _snapshot;
            if (snap.ByNormalizedName.TryGetValue(GameNameMatcher.Normalize(gameName), out entry))
                return true;

            if (GameNameMatcher.TryFuzzyMatch(gameName, snap.TokenizedEntries, out var fuzzyMatch) && fuzzyMatch != null)
            {
                entry = fuzzyMatch;
                _diagnostics.Log($"[RenodxMods] Fuzzy-matched '{gameName}' -> '{fuzzyMatch.GameName}'.");
                return true;
            }

            return false;
        }

        /// <summary>Refreshes the cache from the wiki if the cooldown has elapsed. Never throws —
        /// mirrors CompatibilityListService.CheckForUpdatesAsync exactly (see its comments for why
        /// the cooldown is bypassed on unusable/missing cache).</summary>
        public async Task CheckForUpdatesAsync()
        {
            var config = _componentService.Config;
            var lastCheck = config.LastRenodxModsCheckTime;
            var snap = _snapshot;
            bool hasUsableCache = snap.Cache.Entries.Count > 0 && snap.Cache.SchemaVersion >= CacheSchemaVersion;
            if (hasUsableCache && lastCheck.HasValue && (DateTime.UtcNow - lastCheck.Value).TotalHours < CooldownHours)
                return;

            if (System.Threading.Interlocked.CompareExchange(ref _refreshInProgress, 1, 0) != 0)
                return;

            try
            {
                config.LastRenodxModsCheckTime = DateTime.UtcNow;
                _componentService.SaveConfiguration();

                var response = await GetWithRetryNoRateLimitAsync(() => NetworkService.GetHttpClient(), RawMarkdownUrl, maxRetries: 2, timeoutSeconds: 20);
                if (!response.IsSuccessStatusCode)
                {
                    _diagnostics.Log($"[RenodxMods] Fetch failed with HTTP {(int)response.StatusCode} — keeping existing cache.");
                    return;
                }

                var markdown = await response.Content.ReadAsStringAsync();
                var entries = ParseMarkdownTable(markdown);

                if (entries.Count == 0)
                {
                    _diagnostics.Log("[RenodxMods] Parsed 0 entries — assuming a transient/format issue, keeping existing cache.");
                    return;
                }

                var newCache = new RenodxModsCache { Entries = entries, LastUpdated = DateTime.UtcNow, SchemaVersion = CacheSchemaVersion };
                SaveCache(newCache);
                lock (_lock)
                {
                    _snapshot = new LookupSnapshot(newCache);
                }
                _diagnostics.Log($"[RenodxMods] Refreshed: {entries.Count} entries.");
            }
            catch (Exception ex)
            {
                _diagnostics.Log($"[RenodxMods] Refresh failed (will use existing cache): {ex.Message}");
            }
            finally
            {
                System.Threading.Volatile.Write(ref _refreshInProgress, 0);
                RefreshCompleted?.Invoke(null, EventArgs.Empty);
            }
        }

        /// <summary>
        /// Parses the "| Game | Maintainer | Links | Status |" table. Confirmed 2026-09 via direct
        /// fetch: the Game column is plain text (no markdown link, unlike OptiScaler's own
        /// Compatibility List), and Links holds 0-2 badge links (Nexus and/or Snapshot, in either
        /// order, separated by "&middot;") — extracted by matching the exact alt text of each badge
        /// image rather than assuming a fixed owner/repo, since every maintainer hosts their own
        /// Snapshot build.
        /// </summary>
        // Pure parsing lives in PureRenodxWikiHelper; this only maps the BCL-only rows onto the cache model.
        private static List<RenodxModEntry> ParseMarkdownTable(string markdown) =>
            PureRenodxWikiHelper.ParseModsTable(markdown)
                .Select(row => new RenodxModEntry
                {
                    GameName = row.GameName,
                    SnapshotUrl = row.SnapshotUrl,
                    NexusUrl = row.NexusUrl
                })
                .ToList();

        private void LoadCache()
        {
            try
            {
                if (File.Exists(_cacheFile))
                {
                    var json = File.ReadAllText(_cacheFile);
                    var cache = JsonSerializer.Deserialize(json, OptimizerContext.Default.RenodxModsCache) ?? new();
                    _snapshot = new LookupSnapshot(cache);
                    _diagnostics.Log($"[RenodxMods] Loaded {_snapshot.Cache.Entries.Count} entries from local cache.");
                }
            }
            catch (Exception ex)
            {
                _diagnostics.Log($"[RenodxMods] Failed to load local cache: {ex.Message}");
            }
        }

        private void SaveCache(RenodxModsCache cache)
        {
            try
            {
                var json = JsonSerializer.Serialize(cache, OptimizerContext.Default.RenodxModsCache);
                File.WriteAllText(_cacheFile, json);
            }
            catch (Exception ex)
            {
                _diagnostics.Log($"[RenodxMods] Failed to save local cache: {ex.Message}");
            }
        }
    }
}
