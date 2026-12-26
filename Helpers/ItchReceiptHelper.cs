// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.IO.Compression;
using System.Text.Json;

namespace OptiscalerClient.Helpers;

/// <summary>
/// Parses the metadata the itch.io app leaves in each installed game folder. Current installs
/// write a gzip-compressed <c>.itch/receipt.json.gz</c> whose "game" object carries the title and
/// id; older installs only have a plain <c>.itch/receipt.json</c> with the game id under "cave".
/// The app's own install-location list also lives in a legacy <c>preferences.json</c> map, which
/// this helper reads for users who added locations before the switch to butler's database.
/// Kept BCL-only so the linked-source test project can cover the parsers.
/// </summary>
public static class ItchReceiptHelper
{
    public const string MetadataFolderName = ".itch";
    public const string ReceiptFileName = "receipt.json.gz";
    public const string LegacyReceiptFileName = "receipt.json";
    public const string PreferencesFileName = "preferences.json";

    public sealed record ReceiptInfo(string? Title, string? GameId);

    /// <summary>Upper bound on the decompressed receipt: a small gzip bomb must not exhaust memory.</summary>
    private const int MaxReceiptBytes = 256 * 1024;

    /// <summary>Reads the current gzip receipt. Returns null for malformed or unrelated data.</summary>
    public static ReceiptInfo? ParseNewReceipt(Stream gzipStream)
    {
        try
        {
            using var gzip = new GZipStream(gzipStream, CompressionMode.Decompress, leaveOpen: true);
            using var buffer = new MemoryStream();
            var chunk = new byte[8192];
            int total = 0;
            int read;
            while ((read = gzip.Read(chunk, 0, chunk.Length)) > 0)
            {
                total += read;
                if (total > MaxReceiptBytes) return null;
                buffer.Write(chunk, 0, read);
            }
            buffer.Position = 0;
            using var document = JsonDocument.Parse(buffer);
            if (!document.RootElement.TryGetProperty("game", out var game) ||
                game.ValueKind != JsonValueKind.Object)
                return null;

            return ReadGameInfo(game, "id");
        }
        catch (Exception)
        {
            // A corrupt receipt must not hide the other games in the same install location.
            return null;
        }
    }

    /// <summary>Reads the legacy plain receipt. It only carries the game id, never the title.</summary>
    public static ReceiptInfo? ParseLegacyReceipt(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty("cave", out var cave) ||
                cave.ValueKind != JsonValueKind.Object)
                return null;

            return ReadGameInfo(cave, "gameId");
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static ReceiptInfo? ReadGameInfo(JsonElement element, string idProperty)
    {
        var title = element.TryGetProperty("title", out var titleElement) &&
                    titleElement.ValueKind == JsonValueKind.String
            ? titleElement.GetString()
            : null;
        var gameId = element.TryGetProperty(idProperty, out var idElement)
            ? ReadId(idElement)
            : null;

        return string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(gameId)
            ? null
            : new ReceiptInfo(title, gameId);
    }

    private static string? ReadId(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Number => element.GetRawText(),
        JsonValueKind.String => element.GetString(),
        _ => null
    };

    /// <summary>
    /// Extracts install-location paths from the itch app's preferences.json. The map has changed
    /// shape over time (id -> { id, path } today, raw strings in older builds), so both are accepted.
    /// </summary>
    public static IReadOnlyList<string> ParseInstallLocations(string preferencesJson)
    {
        var result = new List<string>();
        try
        {
            using var document = JsonDocument.Parse(preferencesJson);
            if (!document.RootElement.TryGetProperty("installLocations", out var locations))
                return result;

            if (locations.ValueKind == JsonValueKind.Object)
            {
                foreach (var entry in locations.EnumerateObject())
                    AddLocation(entry.Value, result);
            }
            else if (locations.ValueKind == JsonValueKind.Array)
            {
                foreach (var entry in locations.EnumerateArray())
                    AddLocation(entry, result);
            }
        }
        catch (JsonException)
        {
            // Malformed preferences must not hide the default install location.
        }

        return result;
    }

    private static void AddLocation(JsonElement entry, List<string> result)
    {
        if (entry.ValueKind == JsonValueKind.String)
        {
            AddIfNotEmpty(entry.GetString(), result);
            return;
        }

        if (entry.ValueKind == JsonValueKind.Object &&
            entry.TryGetProperty("path", out var pathElement) &&
            pathElement.ValueKind == JsonValueKind.String)
        {
            AddIfNotEmpty(pathElement.GetString(), result);
        }
    }

    private static void AddIfNotEmpty(string? path, List<string> result)
    {
        if (!string.IsNullOrWhiteSpace(path))
            result.Add(path);
    }

    /// <summary>
    /// Folder names are usually the game's URL slug ("overland", "my_game-2"), and the app only
    /// falls back to them when a receipt has no title. Turn them into something human-readable.
    /// </summary>
    public static string DeriveNameFromFolder(string folderName)
    {
        var trimmed = folderName.Trim();
        if (trimmed.Length == 0)
            return folderName;

        var words = trimmed.Split(['-', '_'], StringSplitOptions.RemoveEmptyEntries);
        var name = string.Join(" ", words.Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
        return string.IsNullOrWhiteSpace(name) ? trimmed : name;
    }
}
