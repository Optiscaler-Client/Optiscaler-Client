// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.RegularExpressions;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests.Logging;

/// <summary>
/// Guards the unified logging contract: production code must log through ILog/IDiagnosticSink,
/// ServiceLog or the DebugWindow legacy adapter rather than calling Debug.WriteLine directly.
/// Only the adapter itself (Services/Logging) is allowed to touch Debug output.
/// </summary>
public sealed class LoggingDisciplineTests
{
    private static readonly Regex DirectDebugWrite = new(
        @"\bDebug\s*\.\s*WriteLine\s*\(",
        RegexOptions.Compiled);

    [Fact]
    public void ProductionCode_DoesNotCallDebugWriteLineOutsideLoggingAdapter()
    {
        var root = TestRepositoryLayout.FindRepositoryRoot();
        var offenders = TestRepositoryLayout.EnumerateProductionSources(root)
            .Where(file => !Path.GetRelativePath(root, file).Replace('\\', '/')
                .StartsWith("Services/Logging/", StringComparison.OrdinalIgnoreCase))
            .SelectMany(file => File.ReadLines(file)
                .Select((line, index) => (line, number: index + 1))
                .Where(entry => DirectDebugWrite.IsMatch(entry.line))
                .Select(entry => $"{Path.GetRelativePath(root, file)}:{entry.number}"))
            .ToArray();

        Assert.Empty(offenders);
    }
}
