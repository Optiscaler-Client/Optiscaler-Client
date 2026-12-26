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
using OptiscalerClient.Services;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using OptiscalerClient.Views;

namespace OptiscalerClient.Models
{
    /// <summary>
    /// Load/save/merge plumbing shared by every <see cref="ReleaseCache{TEntry}"/>. The JSON
    /// options deliberately match the source-generated context (indented, null properties
    /// omitted) so an existing cache file round-trips byte-for-byte.
    /// </summary>
    public static class ReleaseCacheStore
    {
        private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.General)
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };

        /// <summary>Loads a cache file into <paramref name="cache"/> unless it already holds
        /// entries, then invokes <paramref name="rebuild"/> so the caller refreshes its in-memory
        /// version list. A missing or malformed file leaves the cache untouched.</summary>
        public static void Load<TEntry>(
            ReleaseCache<TEntry> cache,
            string file,
            string label,
            Action rebuild) where TEntry : ReleaseEntry
        {
            if (cache.Releases.Count > 0) return;
            if (!File.Exists(file)) return;

            try
            {
                var loaded = JsonSerializer.Deserialize<ReleaseCache<TEntry>>(File.ReadAllText(file), Options);
                if (loaded != null)
                {
                    cache.LastUpdated = loaded.LastUpdated;
                    cache.Releases = loaded.Releases ?? new List<TEntry>();
                    rebuild();
                    AppLogger.Shared.Info($"[{label}] Loaded {cache.Releases.Count} entries from local cache.");
                }
            }
            catch (Exception ex)
            {
                AppLogger.Shared.Info($"[{label}] Failed to load: {ex.Message}");
            }
        }

        /// <summary>Serializes <paramref name="cache"/> to <paramref name="file"/>.</summary>
        public static void Save<TEntry>(
            ReleaseCache<TEntry> cache,
            string file,
            string label) where TEntry : ReleaseEntry
        {
            try
            {
                var json = JsonSerializer.Serialize<ReleaseCache<TEntry>>(cache, Options);
                File.WriteAllText(file, json);
                AppLogger.Shared.Info($"[{label}] Saved {cache.Releases.Count} entries.");
            }
            catch (Exception ex)
            {
                AppLogger.Shared.Info($"[{label}] Failed to save: {ex.Message}");
            }
        }

        /// <summary>Merges a freshly fetched listing into the persistent cache — add new entries,
        /// never remove old ones, refresh only the missing URL and latest flag of existing ones —
        /// then saves and rebuilds the caller's in-memory state. An empty fetch is a no-op.</summary>
        public static void Merge<TEntry>(
            ReleaseCache<TEntry> cache,
            IReadOnlyList<TEntry>? fetched,
            Action save,
            Action rebuild) where TEntry : ReleaseEntry
        {
            if (fetched == null || fetched.Count == 0) return;

            var existing = new HashSet<string>(
                cache.Releases.Select(r => r.Version), StringComparer.OrdinalIgnoreCase);
            foreach (var entry in cache.Releases) entry.IsLatest = false;

            foreach (var entry in fetched)
            {
                if (!existing.Contains(entry.Version))
                {
                    cache.Releases.Add(entry);
                    continue;
                }

                var current = cache.Releases.FirstOrDefault(
                    r => string.Equals(r.Version, entry.Version, StringComparison.OrdinalIgnoreCase));
                if (current == null) continue;

                if (string.IsNullOrEmpty(current.DownloadUrl)) current.DownloadUrl = entry.DownloadUrl;
                current.IsLatest = entry.IsLatest;
            }

            cache.LastUpdated = DateTime.Now;
            save();
            rebuild();
        }
    }
}
