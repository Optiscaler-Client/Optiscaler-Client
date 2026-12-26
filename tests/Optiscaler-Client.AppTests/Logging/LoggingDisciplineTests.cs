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
