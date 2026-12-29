// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Services;

namespace OptiscalerClient.Helpers;

/// <summary>One way to read a bundled <c>assets/configs</c> JSON file. Missing or unreadable
/// assets simply report false; callers then use their documented safe default.</summary>
public interface IAssetConfigLoader
{
    bool TryRead(string fileName, out string content);

    string? Read(string fileName);
}

/// <summary>
/// BCL-only asset loader used by the main window, help pages and version maps. The shipped
/// JSON configs are compiled as Avalonia resources (there are no loose copies next to the
/// executable), so the app injects a resource reader at startup. Tests can keep injecting a
/// directory instead. The file-name argument is always a single name (no directories or
/// traversal), and any IO/decoding failure is swallowed so a missing or corrupt bundled asset
/// can never crash the UI.
/// </summary>
public sealed class AssetConfigLoader : IAssetConfigLoader
{
    private readonly string _configsDirectory;
    private readonly Func<string, bool> _fileExists;
    private readonly Func<string, string> _readAllText;
    private volatile Func<string, string?>? _readResource;

    /// <summary>Loader shared by the running application.</summary>
    public static AssetConfigLoader Instance { get; } = new();

    public AssetConfigLoader(
        string? baseDirectory = null,
        Func<string, bool>? fileExists = null,
        Func<string, string>? readAllText = null,
        Func<string, string?>? readResource = null)
    {
        _configsDirectory = Path.Combine(baseDirectory ?? AppContext.BaseDirectory, "assets", "configs");
        _fileExists = fileExists ?? File.Exists;
        _readAllText = readAllText ?? File.ReadAllText;
        _readResource = readResource;
    }

    /// <summary>
    /// Replaces the loose-file lookup with the supplied resource reader (used by the Avalonia
    /// app to open <c>avares://OptiscalerClient/assets/configs/&lt;name&gt;</c>). The reader
    /// returns null or throws when the asset is absent; callers still get the same safe false.
    /// </summary>
    public void UseResourceReader(Func<string, string?> readResource)
    {
        ArgumentNullException.ThrowIfNull(readResource);
        _readResource = readResource;
    }

    public bool TryRead(string fileName, out string content)
    {
        content = string.Empty;
        try
        {
            if (string.IsNullOrWhiteSpace(fileName)) return false;

            // Reject separators and traversal outright: only a plain file name is accepted.
            var name = Path.GetFileName(fileName.Replace('\\', '/'));
            if (string.IsNullOrEmpty(name) || name != fileName) return false;

            var readResource = _readResource;
            string? text;
            if (readResource != null)
            {
                text = readResource(name);
            }
            else
            {
                var path = Path.Combine(_configsDirectory, name);
                if (!_fileExists(path)) return false;
                text = _readAllText(path);
            }
            if (text == null) return false;

            content = text;
            return true;
        }
        catch (Exception ex)
        {
            ServiceLog.Log($"[AssetConfigLoader] Could not read '{fileName}': {ex.Message}");
            return false;
        }
    }

    public string? Read(string fileName) => TryRead(fileName, out var content) ? content : null;
}
