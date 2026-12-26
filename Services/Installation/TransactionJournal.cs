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
using OptiscalerClient.Helpers;

namespace OptiscalerClient.Services.Installation;

/// <summary>
/// Short-lived, per-install journal of the state immediately before each game-folder mutation.
/// The manifest is an uninstall record; this is the install transaction record, so an update can
/// be restored to its previous version when a later validation or INI operation fails.
/// </summary>
public interface ITransactionJournal : IDisposable
{
    string GameDir { get; }

    /// <summary>Stages the current bytes of a game-relative file (if present) before it changes.</summary>
    void CaptureFile(string relativePath);

    /// <summary>Records which directories in a chain existed before the install created them.</summary>
    void CaptureDirectoryChain(string directoryPath);

    /// <summary>Restores files and removes created directories; never throws for one failing path.</summary>
    RollbackResult Rollback();

    /// <summary>Paths the last <see cref="Rollback"/> could not restore/remove. Gates backup deletion.</summary>
    IReadOnlyList<string> FailedPaths { get; }
}

public class TransactionJournal : ITransactionJournal
{
    private readonly IDiagnosticSink _diagnostics = AppServices.Diagnostics;

    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase
        : StringComparison.Ordinal;

    private readonly string _gameDir;
    private readonly string _stagingDir;
    private readonly Dictionary<string, JournaledFile> _files = new(PathComparer);
    private readonly Dictionary<string, JournaledDirectory> _directories = new(PathComparer);
    private IReadOnlyList<string> _failedPaths = Array.Empty<string>();

    public TransactionJournal(string gameDir, IDiagnosticSink? diagnostics = null)
    {
        _diagnostics = diagnostics ?? AppServices.Diagnostics;
        _gameDir = Path.GetFullPath(gameDir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        _stagingDir = Path.Combine(AppPaths.GetPrivateTempDirectory("install-transactions"), Guid.NewGuid().ToString("N"));
    }

    public string GameDir => _gameDir;

    public IReadOnlyList<string> FailedPaths => _failedPaths;

    public void CaptureFile(string relativePath)
    {
        var normalized = NormalizeRelativePath(relativePath);
        if (_files.ContainsKey(normalized))
            return;

        var sourcePath = GetGamePath(normalized);
        var existed = File.Exists(sourcePath);
        var stagedPath = Path.Combine(_stagingDir, normalized);

        if (existed)
        {
            var stagedDirectory = Path.GetDirectoryName(stagedPath);
            if (!string.IsNullOrEmpty(stagedDirectory))
                Directory.CreateDirectory(stagedDirectory);
            File.Copy(sourcePath, stagedPath, overwrite: true);
        }

        _files.Add(normalized, new JournaledFile(normalized, existed, stagedPath));
    }

    public void CaptureDirectoryChain(string directoryPath)
    {
        var current = Path.GetFullPath(directoryPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        while (IsWithinGameDirectory(current) && !string.Equals(current, _gameDir, PathComparison))
        {
            var relativePath = Path.GetRelativePath(_gameDir, current);
            if (!_directories.ContainsKey(relativePath))
                _directories.Add(relativePath, new JournaledDirectory(relativePath, Directory.Exists(current)));

            if (Directory.Exists(current))
                break;

            var parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent))
                break;
            current = parent;
        }
    }

    public RollbackResult Rollback()
    {
        var result = new RollbackResult();

        var fileActions = _files.Values.Reverse().Select(entry => new RollbackAction(
            entry.RelativePath,
            () =>
            {
                var destinationPath = GetGamePath(entry.RelativePath);
                if (!entry.Existed)
                {
                    if (File.Exists(destinationPath))
                    {
                        File.Delete(destinationPath);
                        result.Deleted++;
                    }
                    return;
                }

                if (!File.Exists(entry.StagedPath))
                    return;

                var destinationDirectory = Path.GetDirectoryName(destinationPath);
                if (!string.IsNullOrEmpty(destinationDirectory))
                    Directory.CreateDirectory(destinationDirectory);
                File.Copy(entry.StagedPath, destinationPath, overwrite: true);
                result.Restored++;
            }));

        RestoreSafety.RollbackAll(fileActions, result,
            (path, ex) => _diagnostics.Log($"[Install] Transaction rollback could not restore '{path}': {ex.Message}"));

        var directoryActions = _directories.Values
            .Where(x => !x.Existed)
            .OrderByDescending(x => x.RelativePath.Length)
            .Select(entry => new RollbackAction(
                entry.RelativePath,
                () =>
                {
                    // A legitimate alias directory (EnsureAgilitySdkCasingAlias) is a symlink,
                    // which the no-links resolver rightly refuses. Removing the link itself
                    // never follows its target, so unlink it first instead of rejecting it.
                    var lexicalPath = Path.Combine(_gameDir, entry.RelativePath);
                    if (SafePath.IsUnderRoot(_gameDir, lexicalPath) && InstallationFileOps.IsLink(lexicalPath))
                    {
                        File.Delete(lexicalPath);
                        result.DirectoriesRemoved++;
                        return;
                    }

                    var directoryPath = GetGamePath(entry.RelativePath);
                    if (Directory.Exists(directoryPath) && !Directory.EnumerateFileSystemEntries(directoryPath).Any())
                    {
                        Directory.Delete(directoryPath, recursive: false);
                        result.DirectoriesRemoved++;
                    }
                }));

        RestoreSafety.RollbackAll(directoryActions, result,
            (path, ex) => _diagnostics.Log($"[Install] Transaction rollback could not remove directory '{path}': {ex.Message}"));

        _failedPaths = result.FailedPaths.ToList();
        return result;
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_stagingDir))
                Directory.Delete(_stagingDir, recursive: true);
        }
        catch (Exception ex)
        {
            _diagnostics.Log($"[Install] Could not remove temporary transaction data: {ex.Message}");
        }
    }

    private string NormalizeRelativePath(string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            throw new ArgumentException("A non-rooted game-relative path is required.", nameof(relativePath));

        // Catch both lexical escapes ("..") and symlinks planted below the game root:
        // the journal must never stage from, or roll back into, a path outside the game.
        if (!SafePath.TryResolveUnderRootWithoutLinks(_gameDir, relativePath, out var resolved) || resolved == null)
            throw new ArgumentException("The transaction path escapes the game directory.", nameof(relativePath));

        var normalized = Path.GetRelativePath(_gameDir, resolved);
        if (normalized == ".")
            throw new ArgumentException("A game-relative file or directory path is required.", nameof(relativePath));

        return normalized;
    }

    private string GetGamePath(string relativePath)
    {
        var path = Path.GetFullPath(Path.Combine(_gameDir, relativePath));
        if (!IsWithinGameDirectory(path) && !string.Equals(path, _gameDir, PathComparison))
            throw new InvalidOperationException("The transaction path escapes the game directory.");
        return path;
    }

    private bool IsWithinGameDirectory(string path)
    {
        var relativePath = Path.GetRelativePath(_gameDir, Path.GetFullPath(path));
        if (relativePath == ".")
            return true;

        return SafePath.TryResolveUnderRootWithoutLinks(_gameDir, relativePath, out _);
    }

    private sealed record JournaledFile(string RelativePath, bool Existed, string StagedPath);
    private sealed record JournaledDirectory(string RelativePath, bool Existed);
}
