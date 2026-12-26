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

using System.Xml.Linq;

namespace OptiscalerClient.Tests;

/// <summary>
/// Shared discovery of the repository root, production source files, and shipped localization
/// dictionaries for source-scanning and localization meta-tests in both test assemblies.
/// </summary>
internal static class TestRepositoryLayout
{
    public static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "OptiscalerClient.csproj")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate the repository root from " + AppContext.BaseDirectory);
    }

    public static IEnumerable<string> EnumerateProductionSources(string root, string? relativeDirectory = null)
    {
        var searchRoot = relativeDirectory is null ? root : Path.Combine(root, relativeDirectory);
        foreach (var file in Directory.EnumerateFiles(searchRoot, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.StartsWith("tests/", StringComparison.OrdinalIgnoreCase) ||
                relative.StartsWith("bin/", StringComparison.OrdinalIgnoreCase) ||
                relative.Contains("/bin/", StringComparison.OrdinalIgnoreCase) ||
                relative.StartsWith("obj/", StringComparison.OrdinalIgnoreCase) ||
                relative.Contains("/obj/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            yield return file;
        }
    }

    public static string LanguageDirectory
    {
        get
        {
            var direct = Path.Combine(AppContext.BaseDirectory, "Languages");
            if (File.Exists(Path.Combine(direct, "Strings.en.axaml")))
                return direct;

            var source = Path.Combine(FindRepositoryRoot(), "Languages");
            if (File.Exists(Path.Combine(source, "Strings.en.axaml")))
                return source;

            throw new DirectoryNotFoundException(
                "Languages folder not found next to the tests or in the repository root.");
        }
    }

    public static List<(string Key, string Value)> ReadLocalizationEntries(
        string path, string? requiredElementName = null)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        return XDocument.Load(path).Descendants()
            .Where(element =>
                (requiredElementName is null || element.Name.LocalName == requiredElementName) &&
                element.Attribute(x + "Key") is not null)
            .Select(element => (Key: element.Attribute(x + "Key")!.Value, Value: element.Value))
            .ToList();
    }
}
