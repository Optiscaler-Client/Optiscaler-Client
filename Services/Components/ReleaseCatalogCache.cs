// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Serialization;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services.Components;

/// <summary>
/// Shared implementation of <see cref="IReleaseCatalogCache{T}"/> for components whose cache
/// uses the common <c>{ LastUpdated, Releases }</c> shape. The wire format and merge semantics
/// match the original cache implementation exactly; only logging moved to the injected sink.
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
