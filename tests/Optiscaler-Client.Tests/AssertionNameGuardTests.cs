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

using System.Text.RegularExpressions;
using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>
/// Source-level guard for a class of silent false positives: a test named "...ReturnsFalse" (or
/// "...ReturnsTrue") whose body never actually asserts that boolean. It previously allowed a
/// method called CachedIniProbe_ReturnsFalseWhenReleaseIsNotDownloaded to pass with only
/// Assert.NotNull. Both test projects are scanned so the rule keeps holding as coverage grows.
/// </summary>
public sealed class AssertionNameGuardTests
{
    private static readonly Regex Declaration = new(
        @"\bpublic\s+(?:async\s+)?(?:void|Task)\s+(?<name>\w*Returns(?:False|True)\w*)\s*\(",
        RegexOptions.Compiled);

    [Fact]
    public void TestNamesClaimingABooleanResultContainTheMatchingAssertion()
    {
        var violations = new List<string>();

        foreach (var file in TestSourceFiles())
        {
            var text = File.ReadAllText(file);
            foreach (Match match in Declaration.Matches(text))
            {
                var name = match.Groups["name"].Value;
                var body = MethodBody(text, match.Index + match.Length);
                var expected = name.Contains("ReturnsFalse", StringComparison.Ordinal)
                    ? "Assert.False("
                    : "Assert.True(";
                if (!body.Contains(expected, StringComparison.Ordinal))
                    violations.Add($"{Path.GetFileName(file)}: {name} has no {expected} assertion");
            }
        }

        Assert.Empty(violations);
    }

    private static IEnumerable<string> TestSourceFiles()
    {
        var root = FindRepositoryRoot();
        var directories = new[] { "Optiscaler-Client.Tests", "Optiscaler-Client.AppTests" };
        foreach (var directory in directories)
        {
            var path = Path.Combine(root, "tests", directory);
            if (!Directory.Exists(path)) continue;
            foreach (var file in Directory.EnumerateFiles(path, "*.cs", SearchOption.AllDirectories))
                if (!file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                    !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
                    yield return file;
        }
    }

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "OptiscalerClient.csproj")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate OptiscalerClient.csproj above the test output directory.");
    }

    /// <summary>Extracts a method body without a full compiler: block bodies by brace counting,
    /// expression-bodied methods by the terminating semicolon.</summary>
    private static string MethodBody(string text, int afterSignature)
    {
        var arrow = text.IndexOf("=>", afterSignature, StringComparison.Ordinal);
        var open = text.IndexOf('{', afterSignature);
        if (arrow >= 0 && (open < 0 || arrow < open))
        {
            var end = text.IndexOf(';', arrow);
            return end < 0 ? text[arrow..] : text[arrow..end];
        }
        if (open < 0) return string.Empty;

        var depth = 0;
        for (var i = open; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0) return text[open..i];
        }
        return text[open..];
    }
}
