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
