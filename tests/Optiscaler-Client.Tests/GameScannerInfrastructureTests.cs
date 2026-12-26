using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

public class GameScannerInfrastructureTests
{
    private sealed class TrackingScanner : GameScannerBase
    {
        private readonly Func<CancellationToken, List<Game>> _core;

        public TrackingScanner(Func<CancellationToken, List<Game>>? core = null)
            => _core = core ?? (_ => new List<Game>());

        public int Calls { get; private set; }
        public CancellationToken LastToken { get; private set; }

        protected override List<Game> ScanCore(CancellationToken cancellationToken)
        {
            Calls++;
            LastToken = cancellationToken;
            return _core(cancellationToken);
        }
    }

    private sealed class StubScanner : IGameScanner
    {
        public CancellationToken LastToken { get; private set; }

        public Task<List<Game>> ScanAsync(CancellationToken cancellationToken = default)
        {
            LastToken = cancellationToken;
            return Task.FromResult(new List<Game>());
        }
    }

    private static Game SampleGame() => new()
    {
        Name = "Sample",
        Platform = GamePlatform.Steam,
        InstallPath = "/games/sample",
        AppId = "12345"
    };

    [Fact]
    public async Task ScanAsync_ForwardsTokenAndKeepsScanResultFields()
    {
        var expected = SampleGame();
        var scanner = new TrackingScanner(_ => [expected]);
        using var cts = new CancellationTokenSource();

        var games = await scanner.ScanAsync(cts.Token);

        Assert.Equal(1, scanner.Calls);
        Assert.Equal(cts.Token, scanner.LastToken);
        var game = Assert.Single(games);
        Assert.Same(expected, game);
        Assert.Equal(GamePlatform.Steam, game.Platform);
        Assert.Equal("/games/sample", game.InstallPath);
        Assert.Equal("12345", game.AppId);
    }

    [Fact]
    public async Task ScanAsync_PreCanceledTokenSkipsCore()
    {
        var scanner = new TrackingScanner();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scanner.ScanAsync(cts.Token));
        Assert.Equal(0, scanner.Calls);
    }

    [Fact]
    public async Task ScanAsync_DoesNotReturnGamesWhenCanceledDuringCore()
    {
        using var cts = new CancellationTokenSource();
        var scanner = new TrackingScanner(_ =>
        {
            cts.Cancel();
            return [SampleGame()];
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scanner.ScanAsync(cts.Token));
        Assert.Equal(1, scanner.Calls);
        Assert.Equal(cts.Token, scanner.LastToken);
    }

    [Fact]
    public async Task ScanAsync_PropagatesCancellationFromCore()
    {
        using var cts = new CancellationTokenSource();
        var scanner = new TrackingScanner(token => throw new OperationCanceledException(token));

        var exception = await Assert.ThrowsAsync<OperationCanceledException>(() => scanner.ScanAsync(cts.Token));
        Assert.Equal(cts.Token, exception.CancellationToken);
    }

    [Fact]
    public void GameScannerBase_ImplementsGameScannerInterface()
        => Assert.IsAssignableFrom<IGameScanner>(new TrackingScanner());

    [Fact]
    public void WindowsRegistry_UsesExpectedScannerOrder()
        => Assert.Equal(
            ["Steam", "Heroic", "Epic", "GOG", "Xbox", "EA", "BattleNet", "Ubisoft", "Itch"],
            ScannerRegistry.CreateDescriptors(isWindows: true).Select(descriptor => descriptor.Key));

    [Fact]
    public void LinuxRegistry_UsesExpectedScannerOrder()
        => Assert.Equal(
            ["Steam", "Heroic", "Lutris", "Itch"],
            ScannerRegistry.CreateDescriptors(isWindows: false).Select(descriptor => descriptor.Key));

    [Fact]
    public void Registry_ZipsDescriptorsWithTheSuppliedScannersInOrder()
    {
        var first = new StubScanner();
        var second = new StubScanner();
        var third = new StubScanner();
        var fourth = new StubScanner();
        var descriptors = ScannerRegistry.CreateDescriptors(isWindows: false);
        var registry = new ScannerRegistry(descriptors, [first, second, third, fourth]);

        var registrations = registry.GetScanners();
        Assert.Equal(4, registrations.Count);
        Assert.Same(first, registrations[0].Scanner);
        Assert.Same(second, registrations[1].Scanner);
        Assert.Same(third, registrations[2].Scanner);
        Assert.Same(fourth, registrations[3].Scanner);
        Assert.Equal("Steam", registrations[0].Descriptor.Key);
        Assert.Equal("Heroic", registrations[1].Descriptor.Key);
        Assert.Equal("Lutris", registrations[2].Descriptor.Key);
        Assert.Equal("Itch", registrations[3].Descriptor.Key);
    }

    [Fact]
    public void Registry_EnableRulesFollowScanSourcesConfig()
    {
        var enabled = new ScanSourcesConfig();
        var disabled = new ScanSourcesConfig
        {
            ScanSteam = false,
            ScanHeroic = false,
            ScanEpic = false,
            ScanGOG = false,
            ScanXbox = false,
            ScanEA = false,
            ScanUbisoft = false,
            ScanLutris = false,
            ScanItch = false
        };

        var windows = ScannerRegistry.CreateDescriptors(isWindows: true).ToList();
        Assert.All(windows, descriptor => Assert.True(descriptor.IsEnabled(enabled)));
        // Battle.net has always been unconditional on Windows.
        Assert.Equal(["BattleNet"],
            windows.Where(descriptor => descriptor.IsEnabled(disabled)).Select(descriptor => descriptor.Key));

        var linux = ScannerRegistry.CreateDescriptors(isWindows: false).ToList();
        Assert.Equal(["Steam", "Heroic"],
            linux.Where(descriptor => descriptor.IsEnabled(new ScanSourcesConfig
            {
                ScanLutris = false,
                ScanItch = false
            }))
                .Select(descriptor => descriptor.Key));
    }

    [Fact]
    public void AllEnabled_KeepsEveryInjectedScannerEnabled()
    {
        var registrations = ScannerRegistry.AllEnabled([new StubScanner(), new StubScanner()]);

        Assert.Equal(2, registrations.Count);
        Assert.All(registrations, registration =>
            Assert.True(registration.Descriptor.IsEnabled(new ScanSourcesConfig())));
    }

    [Fact]
    public void Registry_RejectsMismatchedScannerAndDescriptorCounts()
        => Assert.Throws<ArgumentException>(() =>
            new ScannerRegistry(ScannerRegistry.CreateDescriptors(isWindows: false), [new StubScanner()]));
}
