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

namespace OptiscalerClient.AppTests;

/// <summary>
/// Guards the async discipline established by the SafeFireAndForget helper: production code must
/// not add new un-awaited `_ = SomethingAsync(...)` discards that can swallow faults unobserved.
/// </summary>
public sealed class AsyncDisciplineTests
{
    // Matches an assignment to discard followed by an Async invocation, but not an awaited call
    // (`_ = await FooAsync()`) and not switch/pattern discards (`_ => ...`).
    private static readonly Regex FireAndForgetDiscard = new(
        @"^\s*_\s*=(?![ \t]*await\b)(?![ \t]*=>)[^;\r\n]*\b\w*Async\s*\(",
        RegexOptions.Compiled);

    [Fact]
    public void ProductionCode_HasNoFireAndForgetDiscardAssignments()
    {
        var root = FindRepositoryRoot();
        var offenders = EnumerateProductionSources(root)
            .SelectMany(file => File.ReadLines(file)
                .Select((line, index) => (line, number: index + 1)))
            .Where(entry => FireAndForgetDiscard.IsMatch(entry.line))
            .Select(entry => entry.number)
            .ToArray();

        Assert.Empty(offenders);
    }

    private static IEnumerable<string> EnumerateProductionSources(string root)
    {
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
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

    private static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "OptiscalerClient.csproj")) &&
                Directory.Exists(Path.Combine(dir.FullName, "Services")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate the repository root from " + AppContext.BaseDirectory);
    }
}
