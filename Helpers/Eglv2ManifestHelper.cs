// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Pure parsing of the new Epic Games Launcher ("eglv2") install log and its title caches.
/// Kept out of <c>EpicScanner</c> so the preview-launcher formats can be regression-tested
/// without Avalonia, registry or filesystem access.
/// </summary>
public static class Eglv2ManifestHelper
{
    /// <summary>Last known state of one eglv2 installation.</summary>
    public sealed record Installation(
        string Id,
        string Directory,
        string? ItemId,
        string? AppName,
        bool Complete);

    /// <summary>
    /// Reads installations.jsonl (header line plus append-only state changes). The last record for
    /// each installationId wins; records without an id/dir, and malformed lines, are skipped.
    /// </summary>
    public static Dictionary<string, Installation> ParseInstallations(string jsonl)
    {
        var latest = new Dictionary<string, Installation>(StringComparer.OrdinalIgnoreCase);

        using var reader = new StringReader(jsonl);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;

            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                var id = GetString(root, "installationId");
                var dir = GetString(root, "dir");
                if (id == null || dir == null) continue; // header line or unknown record

                bool complete = root.TryGetProperty("complete", out var c) && c.ValueKind == JsonValueKind.True;
                latest[id] = new Installation(
                    id,
                    dir,
                    GetString(root, "itemId"),
                    GetString(root, "artifactId"),
                    complete);
            }
            catch (JsonException) { /* preview format: skip unreadable lines */ }
        }

        return latest;
    }

    /// <summary>itemId → title from one per-account <c>library-cache.json</c>.</summary>
    public static Dictionary<string, string> ParseLibraryCache(string json)
    {
        var titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
                return titles;

            foreach (var item in items.EnumerateArray())
            {
                var title = GetString(item, "title");
                if (title != null && item.TryGetProperty("appId", out var appId) && GetString(appId, "itemId") is { } itemId)
                    titles.TryAdd(itemId, title);
            }
        }
        catch (JsonException) { /* one broken cache file must not hide the other caches */ }

        return titles;
    }

    /// <summary>itemId → title from the launcher's <c>catalog-cache.json</c>.</summary>
    public static Dictionary<string, string> ParseCatalogCache(string json)
    {
        var titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Object)
                return titles;

            foreach (var entry in items.EnumerateObject())
            {
                if (entry.Value.ValueKind != JsonValueKind.Object) continue;
                if (entry.Value.TryGetProperty("item", out var item) && GetString(item, "title") is { } title)
                    titles.TryAdd(entry.Name, title);
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            /* one broken cache file must not hide the other caches */
        }

        return titles;
    }

    /// <summary>AppId persisted for an installation: itemId, artifactId, then a stable fallback.</summary>
    public static string PickAppId(Installation installation) =>
        installation.ItemId ?? installation.AppName ?? "Unknown";

    /// <summary>Picks the display title: cache lookup by itemId, falling back to the install folder name.</summary>
    public static string PickTitle(IReadOnlyDictionary<string, string> titles, string? itemId, string directory)
    {
        if (itemId != null && titles.TryGetValue(itemId, out var title) && !string.IsNullOrWhiteSpace(title))
            return title;
        return Path.GetFileName(directory.TrimEnd('\\', '/'));
    }

    private static string? GetString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
