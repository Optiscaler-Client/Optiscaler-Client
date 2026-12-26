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
using OptiscalerClient.Tests;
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
        var root = TestRepositoryLayout.FindRepositoryRoot();
        var offenders = TestRepositoryLayout.EnumerateProductionSources(root)
            .SelectMany(file => File.ReadLines(file)
                .Select((line, index) => (line, number: index + 1)))
            .Where(entry => FireAndForgetDiscard.IsMatch(entry.line))
            .Select(entry => entry.number)
            .ToArray();

        Assert.Empty(offenders);
    }
}
