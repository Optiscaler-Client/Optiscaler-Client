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

using OptiscalerClient.Models;
using OptiscalerClient.Services;
using OptiscalerClient.Services.Installation;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests;

/// <summary>
/// Exercises the real install pipeline through <see cref="InstallationOrchestrator"/>, inserting
/// a failing/cancelling step into the ordered plan so the transaction's rollback is observable
/// without a real game. Uses the compiled app services (including the external backup store).
/// </summary>
public sealed class InstallationOrchestratorTests
{
    private const string OriginalProxy = "original-game-dxgi";
    private const string NewScaler = "new-optiscaler-dll";

    [Fact]
    public void PlanBuilder_PreservesProductionStepOrder()
    {
        using var fixture = new TempDirectoryFixture("install-step-order");
        var (_, _, _, plan) = CreatePlan(fixture);

        var context = new InstallationPlanBuilder().Build(plan);

        // The INI layers remain profile -> component adjustments -> final per-game patch, and
        // the manifest is only committed after every layer has been applied.
        Assert.Equal(new[]
        {
            InstallationStepNames.Prepare,
            InstallationStepNames.MainDll,
            InstallationStepNames.AdditionalFiles,
            InstallationStepNames.ShadowedFfx,
            InstallationStepNames.AgilityAlias,
            InstallationStepNames.Streamline,
            InstallationStepNames.DlssEnabler,
            InstallationStepNames.ProfileIni,
            InstallationStepNames.RenoDx,
            InstallationStepNames.Fakenvapi,
            InstallationStepNames.NukemFg,
            InstallationStepNames.FinalIniLayers,
            InstallationStepNames.Commit
        }, plan.Steps.Select(s => s.Name));
        Assert.Equal("in_progress", context.Manifest.OperationStatus);
    }

    [Fact]
    public void FailedStepAfterFileCopies_RestoresOriginalDirectory()
    {
        using var fixture = new TempDirectoryFixture("install-rollback");
        var (game, gameDir, cacheDir, plan) = CreatePlan(fixture);
        var orchestrator = CreateOrchestrator(p => InsertAfter(p, InstallationStepNames.AdditionalFiles,
            new ThrowingStep(new StepFailureException("simulated failure after file copies"))));

        var ex = Assert.Throws<StepFailureException>(() => Run(orchestrator, plan));

        Assert.Equal("simulated failure after file copies", ex.Message);
        AssertGameRestored(gameDir);
        // A fully restored new install's transient backup is disposable (same as before).
        var backupDir = new BackupStoreService().GetFilesDir(game.InstallPath);
        Assert.False(File.Exists(Path.Combine(backupDir, "dxgi.dll")));
    }

    [Fact]
    public void CancellationAfterMidInstall_CleansPartialFilesAndKeepsBackups()
    {
        using var fixture = new TempDirectoryFixture("install-cancel");
        using var cts = new CancellationTokenSource();
        var (game, gameDir, cacheDir, plan) = CreatePlan(fixture, cts.Token);
        var orchestrator = CreateOrchestrator(p => InsertAfter(p, InstallationStepNames.AdditionalFiles,
            new CancellingStep(cts)));

        Assert.ThrowsAny<OperationCanceledException>(() => Run(orchestrator, plan));

        AssertGameRestored(gameDir);
        // Cancellation is a deliberate stop: the backup is the only recovery copy left, so it
        // must not be deleted even though the journal restored every file it could.
        var backupDir = new BackupStoreService().GetFilesDir(game.InstallPath);
        Assert.True(File.Exists(Path.Combine(backupDir, "dxgi.dll")));
    }

    [Fact]
    public void FailedStepAfterIniLayers_PreservesExceptionType()
    {
        using var fixture = new TempDirectoryFixture("install-exception-type");
        var (game, gameDir, cacheDir, plan) = CreatePlan(fixture);
        var orchestrator = CreateOrchestrator(p => InsertAfter(p, InstallationStepNames.ProfileIni,
            new ThrowingStep(new InvalidDataException("simulated failure after ini layers"))));

        var ex = Assert.Throws<InvalidDataException>(() => Run(orchestrator, plan));

        Assert.Equal("simulated failure after ini layers", ex.Message);
        AssertGameRestored(gameDir);
    }

    private static void Run(IInstallationOrchestrator orchestrator, InstallationPlan plan) =>
        orchestrator.InstallAsync(plan).GetAwaiter().GetResult();

    private static IInstallationOrchestrator CreateOrchestrator(Action<InstallationPlan> inject) =>
        new InstallationOrchestrator(new InjectingBuilder(inject));

    private static (Game Game, string GameDir, string CacheDir, InstallationPlan Plan) CreatePlan(
        TempDirectoryFixture fixture, CancellationToken token = default)
    {
        var gameDir = fixture.NewDir("game");
        File.WriteAllText(Path.Combine(gameDir, "dxgi.dll"), OriginalProxy);

        var cacheDir = fixture.NewDir("cache");
        File.WriteAllText(Path.Combine(cacheDir, "OptiScaler.dll"), NewScaler);
        File.WriteAllText(Path.Combine(cacheDir, "OptiScaler.ini"), "[General]\nSomeKey=template\n");
        File.WriteAllText(Path.Combine(cacheDir, "cache-config.txt"), "component file");

        var game = new Game
        {
            Name = "Test Game",
            InstallPath = gameDir,
            Platform = GamePlatform.Manual
        };

        var plan = new InstallationPlan
        {
            Game = game,
            CachePath = cacheDir,
            OverrideGameDir = gameDir,
            InjectionDllName = "dxgi.dll",
            OptiscalerVersion = "v-test",
            CancellationToken = token
        };
        return (game, gameDir, cacheDir, plan);
    }

    private static void InsertAfter(InstallationPlan plan, string stepName, IComponentInstallStep step)
    {
        var index = -1;
        for (var i = 0; i < plan.Steps.Count; i++)
        {
            if (plan.Steps[i].Name == stepName) { index = i + 1; break; }
        }
        Assert.NotEqual(-1, index);
        plan.Steps.Insert(index, step);
    }

    private static void AssertGameRestored(string gameDir)
    {
        Assert.Equal(OriginalProxy, File.ReadAllText(Path.Combine(gameDir, "dxgi.dll")));
        Assert.False(File.Exists(Path.Combine(gameDir, "OptiScaler.dll")));
        Assert.False(File.Exists(Path.Combine(gameDir, "OptiScaler.ini")));
        Assert.False(File.Exists(Path.Combine(gameDir, "cache-config.txt")));
    }

    private sealed class InjectingBuilder : IInstallationPlanBuilder
    {
        private readonly IInstallationPlanBuilder _inner = new InstallationPlanBuilder();
        private readonly Action<InstallationPlan> _inject;

        public InjectingBuilder(Action<InstallationPlan> inject) => _inject = inject;

        public InstallationContext Build(InstallationPlan plan)
        {
            var context = _inner.Build(plan);
            _inject(plan);
            return context;
        }
    }

    private sealed class ThrowingStep : IComponentInstallStep
    {
        private readonly Exception _failure;
        public ThrowingStep(Exception failure) => _failure = failure;
        public string Name => "test-failure";

        public Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw _failure;
        }
    }

    private sealed class CancellingStep : IComponentInstallStep
    {
        private readonly CancellationTokenSource _source;
        public CancellingStep(CancellationTokenSource source) => _source = source;
        public string Name => "test-cancel";

        public Task ExecuteAsync(InstallationContext context, CancellationToken cancellationToken)
        {
            _source.Cancel();
            cancellationToken.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }
    }

    private sealed class StepFailureException : Exception
    {
        public StepFailureException(string message) : base(message) { }
    }
}
