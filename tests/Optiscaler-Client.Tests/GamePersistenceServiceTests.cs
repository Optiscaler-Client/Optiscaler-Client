using System.Text.Json;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

public sealed class GamePersistenceServiceTests : IDisposable
{
    private readonly string _gamesFile = Path.Combine(TestAppEnvironment.Root, "games.json");
    private readonly string _tmpFile = Path.Combine(TestAppEnvironment.Root, "games.json.tmp");

    public GamePersistenceServiceTests()
    {
        // AppPaths caches one root for the whole test process; reset the shared file between tests.
        File.WriteAllText(_gamesFile, "[]");
        if (File.Exists(_tmpFile)) File.Delete(_tmpFile);
    }

    public void Dispose()
    {
        if (File.Exists(_gamesFile)) File.Delete(_gamesFile);
        if (File.Exists(_tmpFile)) File.Delete(_tmpFile);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsGames()
    {
        var service = new GamePersistenceService();
        var games = new List<Game>
        {
            new() { Name = "Cyberpunk 2077", AppId = "1091500", Platform = GamePlatform.Steam, InstallPath = "/games/cp77" },
            new() { Name = "Manual game", AppId = "Manual_" + Guid.NewGuid().ToString("N"), Platform = GamePlatform.Manual }
        };

        service.SaveGames(games);
        var loaded = service.LoadGames();

        Assert.Equal(2, loaded.Count);
        Assert.Contains(loaded, g => g.Name == "Cyberpunk 2077" && g.AppId == "1091500");
        Assert.Contains(loaded, g => g.Name == "Manual game" && g.Platform == GamePlatform.Manual);
    }

    [Fact]
    public void LoadGames_IgnoresLeftoverTempFileFromInterruptedWrite()
    {
        var service = new GamePersistenceService();
        File.WriteAllText(_gamesFile, JsonSerializer.Serialize(
            new List<Game> { new() { Name = "committed", AppId = "committed" } }));
        File.WriteAllText(_tmpFile, JsonSerializer.Serialize(
            new List<Game> { new() { Name = "torn-write", AppId = "torn" } }));

        var loaded = service.LoadGames();

        var game = Assert.Single(loaded);
        Assert.Equal("committed", game.Name);

        service.SaveGames([new Game { Name = "next", AppId = "next" }]);
        Assert.False(File.Exists(_tmpFile));
        Assert.Equal("next", Assert.Single(service.LoadGames()).Name);
    }

    [Fact]
    public void LoadGames_CorruptJsonReturnsEmptyInsteadOfThrowing()
    {
        File.WriteAllText(_gamesFile, "{ not json");
        Assert.Empty(new GamePersistenceService().LoadGames());
    }

    [Fact]
    public void LoadGames_MigratesLegacyManualGamesMisclassifiedAsLutris()
    {
        var appId = "Manual_" + Guid.NewGuid().ToString("N");
        File.WriteAllText(_gamesFile, JsonSerializer.Serialize(new List<Game>
        {
            new() { Name = "Old manual game", AppId = appId, Platform = GamePlatform.Lutris },
            new() { Name = "Real Lutris game", AppId = "lutris-slug", Platform = GamePlatform.Lutris }
        }));

        var loaded = new GamePersistenceService().LoadGames();

        Assert.Equal(GamePlatform.Manual, Assert.Single(loaded, g => g.AppId == appId).Platform);
        Assert.Equal(GamePlatform.Lutris, Assert.Single(loaded, g => g.AppId == "lutris-slug").Platform);
        // Migration must be persisted, not just applied in memory.
        Assert.Equal(GamePlatform.Manual, Assert.Single(new GamePersistenceService().LoadGames(), g => g.AppId == appId).Platform);
    }
}
