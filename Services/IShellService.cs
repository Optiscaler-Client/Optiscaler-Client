// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Services;

/// <summary>
/// Abstraction for OS-level shell operations (opening folders, URLs) so that
/// callers do not need inline <c>OperatingSystem.IsWindows()</c> checks.
/// </summary>
public interface IShellService
{
    /// <summary>Opens <paramref name="path"/> in the platform file manager.</summary>
    void OpenFolder(string path);

    /// <summary>Opens the containing folder of <paramref name="filePath"/> with that file selected/
    /// highlighted, where the platform supports it. Falls back to just opening the containing folder
    /// otherwise.</summary>
    void OpenFolderAndSelect(string filePath);

    /// <summary>Opens <paramref name="url"/> in the default browser.</summary>
    void OpenUrl(string url);
}
