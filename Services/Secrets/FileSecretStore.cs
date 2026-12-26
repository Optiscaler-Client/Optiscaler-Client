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
using System.Security.Cryptography;
using System.Text;

namespace OptiscalerClient.Services;

/// <summary>
/// Owner-only file fallback for systems without an available OS keyring. Secrets live one file per
/// key in a 0700 directory, every file is written atomically with mode 0600 on Unix, and values
/// are never logged. Key names are hashed so arbitrary keys cannot escape the directory.
/// </summary>
public sealed class FileSecretStore : ISecretStore
{
    private readonly string _directory;
    private readonly object _gate = new();

    public FileSecretStore(string directory)
    {
        if (string.IsNullOrWhiteSpace(directory))
            throw new ArgumentException("Secret directory must not be empty.", nameof(directory));
        _directory = Path.GetFullPath(directory);
    }

    public string? Get(string key)
    {
        var path = GetPathForKey(key);
        lock (_gate)
        {
            if (!File.Exists(path)) return null;
            var value = File.ReadAllText(path, Encoding.UTF8);
            return value.Length == 0 ? null : value;
        }
    }

    public void Set(string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            Delete(key);
            return;
        }

        var path = GetPathForKey(key);
        lock (_gate)
        {
            EnsureDirectory();
            var tempPath = Path.Combine(
                _directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
            try
            {
                WriteOwnerOnly(tempPath, value);
                RestrictFile(tempPath);
                File.Move(tempPath, path, overwrite: true);
            }
            finally
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* best effort */ }
            }
        }
    }

    public void Delete(string key)
    {
        var path = GetPathForKey(key);
        lock (_gate)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (FileNotFoundException)
            {
                // Already gone.
            }
        }
    }

    internal string GetPathForKey(string key)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return Path.Combine(_directory, Convert.ToHexString(hash) + ".secret");
    }

    private void EnsureDirectory()
    {
        Directory.CreateDirectory(_directory);
        if (OperatingSystem.IsWindows()) return;
        File.SetUnixFileMode(
            _directory,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    private static void WriteOwnerOnly(string path, string value)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
        };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using var stream = new FileStream(path, options);
        using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        writer.Write(value);
    }

    private static void RestrictFile(string path)
    {
        if (OperatingSystem.IsWindows()) return;
        File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }
}
