// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

namespace OptiscalerClient.Tests;

/// <summary>
/// Deterministic per-test scratch directory. One fixture instance owns one unique root so
/// parallel test classes cannot collide, and <see cref="NewDir"/> hands out labelled children
/// without repeating the temp-path/GUID/cleanup boilerplate in every test class.
/// Also linked into the AppTests project so both suites share the same convention.
/// </summary>
internal sealed class TempDirectoryFixture : IDisposable
{
    public string Root { get; }

    public TempDirectoryFixture(string label = "test")
    {
        Root = Path.Combine(Path.GetTempPath(), $"optic-{label}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Root);
    }

    public string NewDir(string label)
    {
        var dir = Path.Combine(Root, $"{label}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public string WriteFile(string label, string fileName, string contents = "")
    {
        var dir = NewDir(label);
        var path = Path.Combine(dir, fileName);
        File.WriteAllText(path, contents);
        return path;
    }

    public void Dispose()
    {
        // A failing test may leave a read-only file behind; cleanup is best effort so it never
        // masks the assertion failure. The OS cleans the temp folder eventually.
        try { Directory.Delete(Root, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
