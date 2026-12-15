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
using System.Text.Json.Serialization;
using OptiscalerClient.Models;
using OptiscalerClient.Services.Components;

namespace OptiscalerClient.Services.Components;

/// <summary>
/// Shared implementation of <see cref="IReleaseCatalogCache{T}"/> for components whose cache
/// uses the common <c>{ LastUpdated, Releases }</c> shape. The wire format and merge semantics
/// match the original ReleaseCacheStore calls exactly; only logging moved to the injected sink.
/// </summary>
public sealed class ReleaseCatalogCache<T> : IReleaseCatalogCache<T> where T : ReleaseEntry
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.General)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly ReleaseCache<T> _cache;
    private readonly string _file;
    private readonly string _label;
    private readonly Action _rebuild;
    private readonly IDiagnosticSink _diagnostics;

    public ReleaseCatalogCache(
        ReleaseCache<T> cache, string file, string label, Action rebuild, IDiagnosticSink diagnostics)
    {
        _cache = cache;
        _file = file;
        _label = label;
        _rebuild = rebuild;
        _diagnostics = diagnostics;
    }

    public IReadOnlyList<T> Releases => _cache.Releases;
    public DateTime LastUpdated => _cache.LastUpdated;

    public T? Find(string version) => _cache.Releases.FirstOrDefault(
        r => string.Equals(r.Version, version, StringComparison.OrdinalIgnoreCase));

    public void Load()
    {
        if (_cache.Releases.Count > 0) return;
        if (!File.Exists(_file)) return;
        try
        {
            var loaded = JsonSerializer.Deserialize<ReleaseCache<T>>(File.ReadAllText(_file), Options);
            if (loaded != null)
            {
                _cache.LastUpdated = loaded.LastUpdated;
                _cache.Releases = loaded.Releases ?? new List<T>();
                _rebuild();
                _diagnostics.Log($"[{_label}] Loaded {_cache.Releases.Count} entries from local cache.");
            }
        }
        catch (Exception ex)
        {
            _diagnostics.Log($"[{_label}] Failed to load: {ex.Message}");
        }
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(_file, JsonSerializer.Serialize<ReleaseCache<T>>(_cache, Options));
            _diagnostics.Log($"[{_label}] Saved {_cache.Releases.Count} entries.");
        }
        catch (Exception ex)
        {
            _diagnostics.Log($"[{_label}] Failed to save: {ex.Message}");
        }
    }

    public void Merge(IEnumerable<T> fetched)
    {
        var incoming = fetched as IReadOnlyList<T> ?? fetched.ToList();
        if (incoming.Count == 0) return;

        var existing = new HashSet<string>(
            _cache.Releases.Select(r => r.Version), StringComparer.OrdinalIgnoreCase);
        foreach (var entry in _cache.Releases) entry.IsLatest = false;
        foreach (var entry in incoming)
        {
            if (!existing.Contains(entry.Version))
            {
                _cache.Releases.Add(entry);
                continue;
            }

            var current = _cache.Releases.FirstOrDefault(
                r => string.Equals(r.Version, entry.Version, StringComparison.OrdinalIgnoreCase));
            if (current == null) continue;
            if (string.IsNullOrEmpty(current.DownloadUrl)) current.DownloadUrl = entry.DownloadUrl;
            current.IsLatest = entry.IsLatest;
        }

        _cache.LastUpdated = DateTime.Now;
        Save();
        _rebuild();
    }
}
