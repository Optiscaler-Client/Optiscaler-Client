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
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using OptiscalerClient.Helpers;
using OptiscalerClient.Models;
using static OptiscalerClient.Helpers.HttpRetryHelper;

namespace OptiscalerClient.Services
{
    /// <summary>
    /// Downloads, parses and caches the main table of the OptiScaler wiki's Compatibility List
    /// (per-game recommended upscaler inputs / OptiPatcher support / notes), refreshed once a
    /// day at app startup — same pattern as <see cref="ComponentManagementService"/>'s version
    /// caches, but reading raw wiki markdown instead of the GitHub releases API.
    /// </summary>
    public class CompatibilityListService
    {
        private readonly IDiagnosticSink _diagnostics;

        // Raw markdown source — a GitHub wiki page's raw content is served straight from a
        // static CDN host (not api.github.com), so it doesn't count against the GitHub REST API
        // rate limit used elsewhere in the app.
        private const string RawMarkdownUrl = "https://raw.githubusercontent.com/wiki/optiscaler/OptiScaler/Compatibility-List.md";

        /// <summary>Human-facing wiki page, used for the "view more info" link in the UI.</summary>
        public const string WikiUrl = "https://github.com/optiscaler/OptiScaler/wiki/Compatibility-List";

        private const int CooldownHours = 24;

        // Bump whenever CompatibilityListEntry gains a field worth re-fetching for (see
        // CompatibilityListCache.SchemaVersion). A cache saved by an older build deserializes
        // with SchemaVersion 0, which CheckForUpdatesAsync treats as unusable so it refreshes
        // immediately instead of waiting out the normal 24h cooldown on stale/incomplete data.
        private const int CacheSchemaVersion = 4; // 4: re-fetch to fix truncated table parsing

        private const string StateCacheKey = "compatibility-list.state";

        /// <summary>Per-runtime mutable cache/refresh state (formerly static fields on the service).</summary>
        private sealed class CompatibilityRuntimeState
        {
            internal readonly object Lock = new();
            internal readonly object RefreshGate = new();
            internal CompatibilityListCache Cache = new();
            internal Dictionary<string, CompatibilityListEntry> ByNormalizedName = new();
            internal List<(CompatibilityListEntry Entry, HashSet<string> Tokens)> TokenizedEntries = new();
            internal bool LoadedFromDisk;
            internal int RefreshInProgress;
            internal TaskCompletionSource? RefreshCompletion;
            internal GameWikiDetailsCache GameWikiCache = new();
            internal bool GameWikiLoadedFromDisk;
            internal EventHandler? RefreshStarted;
            internal EventHandler? RefreshCompleted;
        }

        private readonly CompatibilityRuntimeState _state;
        private readonly IClock _clock;
        private readonly IAppDataRoot _appDataRoot;

        /// <summary>
        /// Whether a refresh of the unified Compatibility List is currently fetching/parsing the
        /// wiki. Consumers can keep a loading state visible instead of treating an incomplete
        /// cache as a definitive "not found" result.
        /// </summary>
        public bool IsRefreshInProgress => System.Threading.Volatile.Read(ref _state.RefreshInProgress) != 0;

        /// <summary>Raised when a network refresh of the unified Compatibility List begins.</summary>
        public event EventHandler? RefreshStarted
        {
            add => _state.RefreshStarted += value;
            remove => _state.RefreshStarted -= value;
        }

        /// <summary>Raised after an in-progress Compatibility List refresh has finished.</summary>
        public event EventHandler? RefreshCompleted
        {
            add => _state.RefreshCompleted += value;
            remove => _state.RefreshCompleted -= value;
        }

        // Name normalization/tokenization/fuzzy-matching lives in Helpers/GameNameMatcher.cs
        // (extracted from here — this service is where all that tuning was originally developed).

        // Individual game wiki pages are only ever fetched lazily (when the user opens Manage
        // Game for that specific title) rather than eagerly for the whole list - see
        // GetGameWikiDetailsAsync. There's no way to know from the outside when a given page was
        // last edited, so this uses the same 24h cadence as the main list's own cooldown rather
        // than guessing at a longer one.
        private static readonly TimeSpan GameWikiDetailsCooldown = TimeSpan.FromHours(CooldownHours);

        // Only these fields are automated - the rest of an individual page (OS, GPU, Reported By,
        // and especially the free-form Known Issues/Notes prose) varies too much between
        // contributors to parse reliably, and is left for the user to read on the actual wiki
        // page instead. Two spellings for FG are both common in practice (confirmed by sampling
        // the live wiki 2026-08-18: 88 pages use "FG Inputs", 107 use "FG-Settings").
        private static readonly Dictionary<string, string> WikiFieldAliases = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Last Tested Version"] = "LastTestedVersion",
            ["Filename"] = "Filename",
            ["Upscaler Inputs"] = "UpscalerInputs",
            ["FG Inputs"] = "FgInputs",
            ["FG-Settings"] = "FgInputs",
            ["FG Settings"] = "FgInputs",
            ["Known Issues"] = "KnownIssues",
        };

        private readonly string _cacheFile;
        private readonly string _gameWikiCacheFile;
        private readonly ComponentManagementService _componentService;

        public CompatibilityListService(
            IDiagnosticSink? diagnostics = null,
            IRuntimeState? runtimeState = null,
            IClock? clock = null,
            IAppDataRoot? appDataRoot = null,
            ComponentManagementService? componentService = null)
        {
            var runtime = runtimeState ?? AppServices.RuntimeState;
            _diagnostics = diagnostics ?? AppServices.Diagnostics;
            _clock = clock ?? runtime.Clock;
            _appDataRoot = appDataRoot ?? runtime.AppDataRoot;
            _state = runtime.Caches.GetOrCreate(StateCacheKey, () => new CompatibilityRuntimeState());
            _cacheFile = Path.Combine(_appDataRoot.RootPath, "compatibility_list_cache.json");
            _gameWikiCacheFile = Path.Combine(_appDataRoot.RootPath, "game_wiki_details_cache.json");
            // Reuses ComponentManagementService's already-loaded AppConfiguration instead of
            // re-implementing config load/save just for one cooldown timestamp.
            _componentService = componentService ?? AppServices.Components;

            lock (_state.Lock)
            {
                if (!_state.LoadedFromDisk)
                {
                    LoadCache();
                    _state.LoadedFromDisk = true;
                }
                if (!_state.GameWikiLoadedFromDisk)
                {
                    LoadGameWikiCache();
                    _state.GameWikiLoadedFromDisk = true;
                }
            }
        }

        /// <summary>
        /// Looks up recommended config for a game by name. Tries an exact (normalized) match
        /// first, then falls back to token-overlap fuzzy matching for near-identical names that
        /// differ slightly between the local game title and the wiki's (e.g. "Resident Evil 9
        /// Requiem" vs "Resident Evil Requiem"). Purely local — never touches the network, safe
        /// to call synchronously from any window.
        /// </summary>
        public bool TryGetForGame(string? gameName, out CompatibilityListEntry? entry)
        {
            entry = null;
            if (string.IsNullOrWhiteSpace(gameName)) return false;

            lock (_state.Lock)
            {
                if (_state.ByNormalizedName.TryGetValue(GameNameMatcher.Normalize(gameName), out entry))
                    return true;

                if (GameNameMatcher.TryFuzzyMatch(gameName, _state.TokenizedEntries, out var fuzzyMatch) && fuzzyMatch != null)
                {
                    entry = fuzzyMatch;
                    _diagnostics.Log($"[CompatList] Fuzzy-matched '{gameName}' -> '{fuzzyMatch.GameName}'.");
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Refreshes the cache from the wiki if the cooldown has elapsed. Never throws — network
        /// or parsing failures are logged and the existing cache (if any) is kept as-is, since
        /// this runs unattended during app startup and must not be intrusive to the user.
        /// The cooldown is ignored whenever there's no usable cached data yet (first run, a
        /// previous attempt that recorded the cooldown timestamp but never produced any entries,
        /// or a cache saved by an older build that predates the current CacheSchemaVersion) —
        /// otherwise a single failed attempt, or a schema upgrade, would leave the app sitting on
        /// stale/incomplete data for up to 24h with no way to recover short of the user manually
        /// clearing the cache file.
        /// </summary>
        public async Task CheckForUpdatesAsync()
        {
            // A second caller must wait for the refresh already in progress before consulting the
            // cooldown: the first caller stamps LastCompatListCheckTime before fetching, so a
            // cooldown check first would let the second caller return stale data immediately.
            TaskCompletionSource? waitFor;
            lock (_state.RefreshGate)
            {
                waitFor = _state.RefreshInProgress != 0
                    ? _state.RefreshCompletion ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)
                    : null;
            }
            if (waitFor != null)
            {
                _diagnostics.Log("[CompatList] Refresh already in progress — waiting for it.");
                await waitFor.Task;
                return;
            }

            var config = _componentService.Config;
            var lastCheck = config.LastCompatListCheckTime;
            bool hasUsableCache;
            lock (_state.Lock) { hasUsableCache = _state.Cache.Entries.Count > 0 && _state.Cache.SchemaVersion >= CacheSchemaVersion; }
            if (hasUsableCache && lastCheck.HasValue && (_clock.UtcNow - lastCheck.Value).TotalHours < CooldownHours)
            {
                _diagnostics.Log($"[CompatList] Skipping refresh, last check was {(_clock.UtcNow - lastCheck.Value):hh\\:mm\\:ss} ago.");
                return;
            }

            // Re-check the gate atomically after the cooldown check: another caller may have
            // started a refresh in the meantime.
            TaskCompletionSource? waitForSecond = null;
            lock (_state.RefreshGate)
            {
                if (_state.RefreshInProgress != 0)
                {
                    waitForSecond = _state.RefreshCompletion ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                }
                else
                {
                    _state.RefreshInProgress = 1;
                    _state.RefreshCompletion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                }
            }
            if (waitForSecond != null)
            {
                _diagnostics.Log("[CompatList] Refresh already in progress — waiting for it.");
                await waitForSecond.Task;
                return;
            }

            try
            {
                _state.RefreshStarted?.Invoke(null, EventArgs.Empty);

                // Recorded before the request so a failed attempt doesn't retry on every launch.
                config.LastCompatListCheckTime = _clock.UtcNow;
                _componentService.SaveConfiguration();

                using var response = await GetWithRetryNoRateLimitAsync(() => NetworkService.GetHttpClient(), RawMarkdownUrl, maxRetries: 2, timeoutSeconds: 20);
                if (!response.IsSuccessStatusCode)
                {
                    _diagnostics.Log($"[CompatList] Fetch failed with HTTP {(int)response.StatusCode} — keeping existing cache.");
                    return;
                }

                var markdown = await response.Content.ReadAsStringAsync();
                var entries = ParseMarkdownTables(markdown);

                if (entries.Count == 0)
                {
                    var preview = markdown.Length > 120 ? markdown.Substring(0, 120) : markdown;
                    preview = preview.Replace("\n", "\\n").Replace("\r", "");
                    _diagnostics.Log($"[CompatList] Parsed 0 entries — HTTP {(int)response.StatusCode}, {markdown.Length} chars received, starts with: \"{preview}\". Assuming a transient/format issue, keeping existing cache.");
                    return;
                }

                lock (_state.Lock)
                {
                    _state.Cache = new CompatibilityListCache { Entries = entries, LastUpdated = _clock.UtcNow, SchemaVersion = CacheSchemaVersion };
                    SaveCache();
                    RebuildLookup();
                }
                _diagnostics.Log($"[CompatList] Refreshed: {entries.Count} entries.");
            }
            catch (Exception ex)
            {
                // Deliberately swallowed: this is a background refresh the user never asked for,
                // so a network hiccup must never surface a dialog or break app startup.
                _diagnostics.Log($"[CompatList] Refresh failed (will use existing cache): {ex.Message}");
            }
            finally
            {
                TaskCompletionSource? completion;
                lock (_state.RefreshGate)
                {
                    System.Threading.Volatile.Write(ref _state.RefreshInProgress, 0);
                    completion = _state.RefreshCompletion;
                    _state.RefreshCompletion = null;
                }
                try { _state.RefreshCompleted?.Invoke(null, EventArgs.Empty); }
                catch (Exception ex) { _diagnostics.Log($"[CompatList] RefreshCompleted handler failed: {ex.Message}"); }
                completion?.TrySetResult();
            }
        }

        /// <summary>
        /// Lazily fetches and parses a game's individual wiki page (only the handful of fields
        /// listed in <see cref="WikiFieldAliases"/> plus a Known Issues count - see GameWikiDetails).
        /// Only called on demand, from Manage Game for the one game being opened - never during
        /// the bulk daily refresh, so this can't flood the wiki with requests for the whole list.
        /// Individual pages are served from raw.githubusercontent.com, same as the main list, so
        /// this doesn't touch the GitHub REST API's rate limit either. Falls back to a previously
        /// cached (possibly stale) result rather than null on a transient failure, and never throws.
        /// </summary>
        public async Task<GameWikiDetails?> GetGameWikiDetailsAsync(CompatibilityListEntry entry)
        {
            if (string.IsNullOrWhiteSpace(entry?.WikiPageSlug)) return null;
            var slug = entry.WikiPageSlug;

            lock (_state.Lock)
            {
                if (_state.GameWikiCache.BySlug.TryGetValue(slug, out var fresh)
                    && (_clock.UtcNow - fresh.FetchedUtc) < GameWikiDetailsCooldown)
                {
                    return fresh.Details;
                }
            }

            var pageUrl = $"https://github.com/optiscaler/OptiScaler/wiki/{slug}";
            var rawUrl = $"https://raw.githubusercontent.com/wiki/optiscaler/OptiScaler/{slug}.asciidoc";

            try
            {
                using var response = await GetWithRetryNoRateLimitAsync(() => NetworkService.GetHttpClient(), rawUrl, maxRetries: 1, timeoutSeconds: 15);
                if (!response.IsSuccessStatusCode)
                {
                    _diagnostics.Log($"[CompatList] No individual wiki page for '{slug}' (HTTP {(int)response.StatusCode}).");
                    return GetCachedGameWikiDetailsOrNull(slug);
                }

                var asciidoc = await response.Content.ReadAsStringAsync();
                var details = ParseGameWikiPage(asciidoc, pageUrl);
                if (details == null)
                {
                    _diagnostics.Log($"[CompatList] Could not parse individual wiki page for '{slug}'.");
                    return GetCachedGameWikiDetailsOrNull(slug);
                }

                lock (_state.Lock)
                {
                    _state.GameWikiCache.BySlug[slug] = new GameWikiDetailsCacheEntry { Details = details, FetchedUtc = _clock.UtcNow };
                    SaveGameWikiCache();
                }
                return details;
            }
            catch (Exception ex)
            {
                _diagnostics.Log($"[CompatList] Failed to fetch individual wiki page for '{slug}': {ex.Message}");
                return GetCachedGameWikiDetailsOrNull(slug);
            }
        }

        /// <summary>
        /// Returns whatever is cached for this game's wiki page right now — even if the cooldown
        /// has expired — without ever touching the network. Null only if this slug has never been
        /// fetched before. Lets callers show existing data immediately while GetGameWikiDetailsAsync
        /// silently checks for something newer in the background instead of blocking on it (see
        /// ManageGameWindow.PopulateCompatibilitySidebar/PopulateWikiDetailsAsync).
        /// </summary>
        public GameWikiDetails? GetCachedGameWikiDetails(CompatibilityListEntry? entry)
        {
            if (string.IsNullOrWhiteSpace(entry?.WikiPageSlug)) return null;
            return GetCachedGameWikiDetailsOrNull(entry.WikiPageSlug);
        }

        private GameWikiDetails? GetCachedGameWikiDetailsOrNull(string slug)
        {
            lock (_state.Lock)
            {
                return _state.GameWikiCache.BySlug.TryGetValue(slug, out var stale) ? stale.Details : null;
            }
        }

        /// <summary>
        /// Parses the small set of automated fields out of an individual wiki page's AsciiDoc
        /// table (format confirmed 2026-08-18 against CL-Template.asciidoc and several live pages).
        /// Cell values are found by locating each "|**Label**" header line and taking everything
        /// up to the next one; that block is either a single "|value" line or an "a|" block of
        /// "* item" bullets (nested "**" sub-bullets are skipped for these fields - real pages
        /// only use them under Known Issues/Notes, never under the short fields parsed here).
        /// Returns null only if the page doesn't look like this template at all (e.g. a 404's
        /// HTML error page slipped through) - a page that parses but has none of our fields still
        /// returns an (empty) GameWikiDetails, since that's a legitimate outcome for a sparse entry.
        /// </summary>
        private static GameWikiDetails? ParseGameWikiPage(string asciidoc, string pageUrl)
        {
            var normalized = asciidoc.Replace("\r\n", "\n");
            var labelMatches = Regex.Matches(normalized, @"^\|\*\*([^*]+)\*\*\s*$", RegexOptions.Multiline);
            if (labelMatches.Count == 0) return null;

            var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < labelMatches.Count; i++)
            {
                var label = labelMatches[i].Groups[1].Value.Trim();
                if (!WikiFieldAliases.TryGetValue(label, out var key)) continue;

                var start = labelMatches[i].Index + labelMatches[i].Length;
                var end = (i + 1 < labelMatches.Count) ? labelMatches[i + 1].Index : normalized.Length;
                var block = normalized.Substring(start, end - start);

                fields[key] = key == "KnownIssues"
                    ? CountTopLevelBullets(block).ToString(CultureInfo.InvariantCulture)
                    : ExtractSingleFieldValue(block);
            }

            fields.TryGetValue("KnownIssues", out var knownIssuesStr);
            int.TryParse(knownIssuesStr, out var knownIssuesCount);

            return new GameWikiDetails
            {
                LastTestedVersion = fields.GetValueOrDefault("LastTestedVersion", ""),
                Filename = fields.GetValueOrDefault("Filename", ""),
                UpscalerInputs = fields.GetValueOrDefault("UpscalerInputs", ""),
                FgInputs = fields.GetValueOrDefault("FgInputs", ""),
                KnownIssuesCount = knownIssuesCount,
                PageUrl = pageUrl
            };
        }

        private static string ExtractSingleFieldValue(string block)
        {
            var contentLines = new List<string>();
            foreach (var raw in block.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0)
                {
                    // The block always starts with the newline that ended the "|**Label**" line
                    // itself, so the first blank line must be skipped rather than treated as the
                    // end of the cell - only a blank line AFTER real content ends it.
                    if (contentLines.Count > 0) break;
                    continue;
                }
                if (line == "|===") break;             // ran into the table's closing marker
                if (line == "a|") continue;            // block-content marker, carries no text itself
                if (line.StartsWith("**")) continue;   // nested sub-bullet, too detailed for these fields
                if (line.StartsWith("|")) line = line.Substring(1).Trim();
                else if (line.StartsWith("*")) line = line.Substring(1).Trim();
                if (line.Length > 0) contentLines.Add(line);
            }

            return CleanAsciiDocInline(string.Join(", ", contentLines));
        }

        private static int CountTopLevelBullets(string block)
        {
            int count = 0;
            foreach (var raw in block.Split('\n'))
            {
                var line = raw.Trim();
                if (line == "|===") break;
                if (line.StartsWith("* ") || line == "*") count++;
            }
            return count;
        }

        private static string CleanAsciiDocInline(string text)
        {
            // Deprecated/broken options are struck through rather than removed from the wiki
            // (e.g. "DLSS, XeSS, +++<s>FSR3</s>+++"). Dropping the whole segment, instead of just
            // unwrapping it to plain text, avoids presenting a crossed-out option as if it worked.
            text = Regex.Replace(text, @"\+\+\+\s*<s>.*?</s>\s*\+\+\+", "", RegexOptions.Singleline | RegexOptions.IgnoreCase);
            // AsciiDoc external link: https://example.com[Label] -> Label
            text = Regex.Replace(text, @"https?://\S+?\[([^\]]*)\]", "$1");
            // Bold/italic/code markers - not meaningful in these short technical fields.
            text = text.Replace("*", "").Replace("_", "").Replace("`", "");
            // A dropped strikethrough segment can leave "a, , b" or a trailing/leading comma behind.
            text = Regex.Replace(text, @"\s*,\s*,\s*", ", ");
            text = Regex.Replace(text, @"^,\s*|,\s*$", "");
            return Regex.Replace(text, @"\s+", " ").Trim();
        }

        private void LoadGameWikiCache()
        {
            try
            {
                if (File.Exists(_gameWikiCacheFile))
                {
                    var json = File.ReadAllText(_gameWikiCacheFile);
                    _state.GameWikiCache = JsonSerializer.Deserialize(json, OptimizerContext.Default.GameWikiDetailsCache) ?? new();
                    _diagnostics.Log($"[CompatList] Loaded {_state.GameWikiCache.BySlug.Count} cached game wiki page(s) from disk.");
                }
            }
            catch (Exception ex)
            {
                _diagnostics.Log($"[CompatList] Failed to load game wiki details cache: {ex.Message}");
            }
        }

        private void SaveGameWikiCache()
        {
            lock (_state.Lock)
            {
                try
                {
                    var json = JsonSerializer.Serialize(_state.GameWikiCache, OptimizerContext.Default.GameWikiDetailsCache);
                    File.WriteAllText(_gameWikiCacheFile, json);
                }
                catch (Exception ex)
                {
                    _diagnostics.Log($"[CompatList] Failed to save game wiki details cache: {ex.Message}");
                }
            }
        }

        private static List<CompatibilityListEntry> ParseMarkdownTables(string markdown)
        {
            var lines = markdown.Replace("\r\n", "\n").Split('\n');

            var mainHeaderIndex = FindTableHeader(lines, IsMainTableHeaderRow);
            var lumaHeaderIndex = FindTableHeader(lines, IsLumaUnrealEngineTableHeaderRow);

            var mainEntries = mainHeaderIndex >= 0
                ? ParseTableRows(lines, mainHeaderIndex + 2, isLumaUnrealEngine: false)
                : new List<CompatibilityListEntry>();
            var lumaEntries = lumaHeaderIndex >= 0
                ? ParseTableRows(lines, lumaHeaderIndex + 2, isLumaUnrealEngine: true)
                : new List<CompatibilityListEntry>();

            return MergeTables(mainEntries, lumaEntries);
        }

        private static int FindTableHeader(string[] lines, Func<string, bool> isHeader)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                if (isHeader(lines[i])) return i;
            }
            return -1;
        }

        private static List<CompatibilityListEntry> ParseTableRows(string[] lines, int firstRowIndex, bool isLumaUnrealEngine)
        {
            var entries = new List<CompatibilityListEntry>();
            for (int i = firstRowIndex; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#")) break; // blank line or next heading ends the table
                // A row occasionally loses its leading "|" through a hand-edit of the wiki (seen on
                // the live page for "Metro Exodus: Enhanced Edition") - tolerate it instead of
                // treating it as the end of the table, which would silently drop every entry after it.
                if (!line.StartsWith("|")) line = "|" + line;

                var cells = line.Split('|');
                // cells[0] and cells[^1] are the empty strings before/after the leading/trailing "|".
                // The Luma table has no OptiPatcher column, so its Notes cell is at index 4 instead of 5.
                if (cells.Length < (isLumaUnrealEngine ? 5 : 6)) continue;

                var gameCell = cells[1].Trim();
                if (gameCell.Length == 0) continue;

                try
                {
                    var (gameName, wikiSlug) = ParseGameCell(gameCell);
                    entries.Add(new CompatibilityListEntry
                    {
                        GameName = gameName,
                        WikiPageSlug = wikiSlug,
                        Status = ParseStatus(cells[2]),
                        UpscalerInputs = CleanText(cells[3]),
                        OptiPatcherSupported = !isLumaUnrealEngine && cells[4].Trim().Length > 0,
                        Notes = CleanText(cells[isLumaUnrealEngine ? 4 : 5]),
                        IsLumaUnrealEngine = isLumaUnrealEngine
                    });
                }
                catch (Exception ex)
                {
                    // A single malformed row (hand-edited wiki) shouldn't abort the whole parse.
                    AppServices.Diagnostics.Log($"[CompatList] Skipped malformed row: {ex.Message}");
                }
            }

            return entries;
        }

        /// <summary>
        /// Combines both wiki tables into one lookup list. If a title appears in both, retain the
        /// primary table's more complete configuration while preserving the fact that it is also
        /// covered by Luma Unreal Engine.
        /// </summary>
        private static List<CompatibilityListEntry> MergeTables(
            List<CompatibilityListEntry> mainEntries,
            List<CompatibilityListEntry> lumaEntries)
        {
            var merged = new List<CompatibilityListEntry>(mainEntries);
            var byName = new Dictionary<string, CompatibilityListEntry>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in merged)
            {
                var key = GameNameMatcher.Normalize(entry.GameName);
                if (key.Length > 0 && !byName.ContainsKey(key)) byName[key] = entry;
            }

            foreach (var lumaEntry in lumaEntries)
            {
                var key = GameNameMatcher.Normalize(lumaEntry.GameName);
                if (key.Length == 0 || !byName.TryGetValue(key, out var existing))
                {
                    merged.Add(lumaEntry);
                    if (key.Length > 0) byName[key] = lumaEntry;
                    continue;
                }

                existing.IsLumaUnrealEngine = true;
                if (existing.Status == CompatibilityStatus.Unconfirmed)
                    existing.Status = lumaEntry.Status;
                if (string.IsNullOrWhiteSpace(existing.UpscalerInputs))
                    existing.UpscalerInputs = lumaEntry.UpscalerInputs;
                if (string.IsNullOrWhiteSpace(existing.Notes))
                    existing.Notes = lumaEntry.Notes;
                if (string.IsNullOrWhiteSpace(existing.WikiPageSlug))
                    existing.WikiPageSlug = lumaEntry.WikiPageSlug;
            }

            return merged;
        }

        private static bool IsMainTableHeaderRow(string line)
        {
            var cells = line.Trim().Split('|');
            if (cells.Length < 3) return false;

            return string.Equals(cells[1].Trim(), "Game", StringComparison.OrdinalIgnoreCase)
                && cells[2].Trim().StartsWith("Compatibility", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsLumaUnrealEngineTableHeaderRow(string line)
        {
            var cells = line.Trim().Split('|');
            if (cells.Length < 5) return false;

            return string.Equals(cells[1].Trim(), "Game", StringComparison.OrdinalIgnoreCase)
                && cells[2].Trim().StartsWith("Compatibility", StringComparison.OrdinalIgnoreCase)
                && cells[3].Trim().StartsWith("Upscaler", StringComparison.OrdinalIgnoreCase)
                && cells[4].Trim().StartsWith("Notes", StringComparison.OrdinalIgnoreCase);
        }

        private static CompatibilityStatus ParseStatus(string cell)
        {
            if (cell.Contains("✅")) return CompatibilityStatus.Compatible;
            if (cell.Contains("❌")) return CompatibilityStatus.NotCompatible;
            if (cell.Contains("💥")) return CompatibilityStatus.SingleOsOnly;
            return CompatibilityStatus.Unconfirmed;
        }

        private static string StripMarkdownLink(string cell)
        {
            // "[Game Name](slug)" -> "Game Name"; plain "Game Name" passes through unchanged.
            return Regex.Replace(cell.Trim(), @"\[([^\]]*)\]\([^\)]*\)", "$1").Trim();
        }

        /// <summary>
        /// Splits the Game column's "[Game Name](slug)" markdown link into display name and wiki
        /// page slug. Confirmed 2026-08-18 against the live wiki: 206 of 207 rows link with a bare
        /// relative slug (e.g. "Hogwarts-Legacy"); the one exception used a full URL to the same
        /// wiki instead, hence normalizing anything after "/wiki/" rather than assuming bare slugs
        /// only. A cell with no link at all yields an empty slug - that game just has no individual
        /// page to look up, which callers already treat as "nothing to fetch," not an error.
        /// </summary>
        private static (string Name, string Slug) ParseGameCell(string cell)
        {
            var match = Regex.Match(cell.Trim(), @"^\[([^\]]*)\]\(([^\)]*)\)$");
            if (!match.Success)
                return (cell.Trim(), "");

            var name = match.Groups[1].Value.Trim();
            var href = match.Groups[2].Value.Trim();

            const string wikiMarker = "/wiki/";
            var idx = href.IndexOf(wikiMarker, StringComparison.OrdinalIgnoreCase);
            var slug = idx >= 0 ? href.Substring(idx + wikiMarker.Length) : href;

            return (name, slug.Trim());
        }

        private static string CleanText(string cell)
        {
            var text = cell.Trim();
            if (text.Length == 0) return "";

            text = Regex.Replace(text, @"\[([^\]]*)\]\([^\)]*\)", "$1"); // [text](url) -> text
            text = Regex.Replace(text, @"<br\s*/?>", " ", RegexOptions.IgnoreCase);
            text = text.Replace("**", "").Replace("`", "");
            text = Regex.Replace(text, @"\s+", " ").Trim();
            return text;
        }

        private void RebuildLookup()
        {
            lock (_state.Lock)
            {
                var map = new Dictionary<string, CompatibilityListEntry>();
                var tokenized = new List<(CompatibilityListEntry, HashSet<string>)>();

                foreach (var entry in _state.Cache.Entries)
                {
                    var key = GameNameMatcher.Normalize(entry.GameName);
                    if (key.Length == 0) continue;

                    if (!map.ContainsKey(key))
                    {
                        map[key] = entry;
                    }
                    else
                    {
                        AppServices.Diagnostics.Log($"[CompatList] Duplicate normalized name '{key}' — keeping first occurrence.");
                    }

                    tokenized.Add((entry, GameNameMatcher.Tokenize(entry.GameName)));
                }

                _state.ByNormalizedName = map;
                _state.TokenizedEntries = tokenized;
            }
        }

        private void LoadCache()
        {
            lock (_state.Lock)
            {
                try
                {
                    if (File.Exists(_cacheFile))
                    {
                        var json = File.ReadAllText(_cacheFile);
                        _state.Cache = JsonSerializer.Deserialize(json, OptimizerContext.Default.CompatibilityListCache) ?? new();
                        RebuildLookup();
                        _diagnostics.Log($"[CompatList] Loaded {_state.Cache.Entries.Count} entries from local cache.");
                    }
                }
                catch (Exception ex)
                {
                    _diagnostics.Log($"[CompatList] Failed to load local cache: {ex.Message}");
                }
            }
        }

        private void SaveCache()
        {
            lock (_state.Lock)
            {
                try
                {
                    var json = JsonSerializer.Serialize(_state.Cache, OptimizerContext.Default.CompatibilityListCache);
                    File.WriteAllText(_cacheFile, json);
                }
                catch (Exception ex)
                {
                    _diagnostics.Log($"[CompatList] Failed to save local cache: {ex.Message}");
                }
            }
        }
    }
}
