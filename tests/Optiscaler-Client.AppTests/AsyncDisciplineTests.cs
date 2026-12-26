// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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
