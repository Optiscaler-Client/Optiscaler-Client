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
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests;

/// <summary>
/// The service layer must log only through the shared diagnostic seam. These tests use the real
/// compiled app services so they catch a service that still reaches for the UI debug window.
/// </summary>
public sealed class ServiceDiagnosticSinkTests
{
    [Fact]
    public void InstallAndUpdateFlow_WritesMessagesToWiredSink()
    {
        using var fixture = new TempDirectoryFixture("sink-install-flow");
        var gameDir = fixture.NewDir("game");
        var cacheDir = fixture.NewDir("cache");
        File.WriteAllText(Path.Combine(gameDir, "dxgi.dll"), "original-game-dll");
        File.WriteAllText(Path.Combine(cacheDir, "OptiScaler.dll"), "new-optiscaler-dll");
        File.WriteAllText(Path.Combine(cacheDir, "OptiScaler.ini"), "[General]\nSomeKey=template\n");

        var game = new Game
        {
            Name = "Sink Test Game",
            InstallPath = gameDir,
            Platform = GamePlatform.Manual
        };
        var sink = new CapturingSink();

        // Constructed before wiring on purpose: services capture the shared forwarder, so a
        // sink installed later at startup (or by a test) must still receive their messages.
        var installations = new GameInstallationService();
        AppServices.UseDiagnostics(sink);
        try
        {
            installations.InstallOptiScaler(
                game, cacheDir, injectionDllName: "dxgi.dll", overrideGameDir: gameDir,
                optiscalerVersion: "v-sink-test");

            // A second pass is an update against the manifest committed by the first one.
            installations.InstallOptiScaler(
                game, cacheDir, injectionDllName: "dxgi.dll", overrideGameDir: gameDir,
                optiscalerVersion: "v-sink-test");
        }
        finally
        {
            AppServices.UseDiagnostics(NullDiagnosticSink.Instance);
        }

        var messages = sink.Messages;
        Assert.Contains(messages, m => m.Contains("[Install] Starting OptiScaler installation for game: Sink Test Game", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.Contains("[Install] Cache contains", StringComparison.Ordinal));
        Assert.Contains(messages, m => m.Contains("[Install] Using override game directory", StringComparison.Ordinal));
        Assert.Equal(2, messages.Count(m => m.Contains("[Install] Starting OptiScaler installation", StringComparison.Ordinal)));
    }

    [Fact]
    public void ServicesSource_DoesNotReferenceDebugWindow()
    {
        var root = FindRepositoryRoot();
        var servicesDir = Path.Combine(root, "Services");
        var sources = Directory.GetFiles(servicesDir, "*.cs", SearchOption.AllDirectories);
        Assert.NotEmpty(sources);

        var offenders = sources
            .Where(file => Regex.IsMatch(File.ReadAllText(file), @"\bDebugWindow\b"))
            .Select(file => Path.GetRelativePath(root, file))
            .ToArray();

        Assert.Empty(offenders);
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

    private sealed class CapturingSink : IDiagnosticSink
    {
        private readonly object _lock = new();
        private readonly List<string> _messages = new();

        public IReadOnlyList<string> Messages
        {
            get { lock (_lock) return _messages.ToArray(); }
        }

        public void Log(string message)
        {
            lock (_lock) _messages.Add(message);
        }

        public void Log(Func<string> messageFactory)
        {
            lock (_lock) _messages.Add(messageFactory());
        }
    }
}
