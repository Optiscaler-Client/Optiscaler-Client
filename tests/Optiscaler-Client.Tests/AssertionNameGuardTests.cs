// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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
        var root = TestRepositoryLayout.FindRepositoryRoot();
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
