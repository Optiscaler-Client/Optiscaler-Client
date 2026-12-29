// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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

        var game = TestModelFactories.Game("Sink Test Game", gameDir, GamePlatform.Manual);
        var sink = new CapturingDiagnosticSink();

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
        var root = TestRepositoryLayout.FindRepositoryRoot();
        var sources = TestRepositoryLayout.EnumerateProductionSources(root, "Services").ToArray();
        Assert.NotEmpty(sources);

        var offenders = sources
            .Where(file => Regex.IsMatch(File.ReadAllText(file), @"\bDebugWindow\b"))
            .Select(file => Path.GetRelativePath(root, file))
            .ToArray();

        Assert.Empty(offenders);
    }
}
