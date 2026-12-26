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
using System.IO;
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
/// BCL-only asset loader used by the main window and the help page service, which previously
/// each built their own path and called File.ReadAllText. The file-name argument is always a
/// single name (no directories or traversal), and any IO/decoding failure is swallowed so a
/// missing or corrupt bundled asset can never crash the UI.
/// </summary>
public sealed class AssetConfigLoader : IAssetConfigLoader
{
    private readonly string _configsDirectory;
    private readonly Func<string, bool> _fileExists;
    private readonly Func<string, string> _readAllText;

    /// <summary>Loader rooted at the running application's base directory.</summary>
    public static AssetConfigLoader Instance { get; } = new();

    public AssetConfigLoader(
        string? baseDirectory = null,
        Func<string, bool>? fileExists = null,
        Func<string, string>? readAllText = null)
    {
        _configsDirectory = Path.Combine(baseDirectory ?? AppContext.BaseDirectory, "assets", "configs");
        _fileExists = fileExists ?? File.Exists;
        _readAllText = readAllText ?? File.ReadAllText;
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

            var path = Path.Combine(_configsDirectory, name);
            if (!_fileExists(path)) return false;

            var text = _readAllText(path);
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
