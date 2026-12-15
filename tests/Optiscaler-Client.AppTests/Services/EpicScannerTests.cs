using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Unit tests for <see cref="EpicScanner"/>: legacy launcher <c>.item</c> manifests and the new
/// launcher's (Early Preview) <c>installations.jsonl</c> + library/catalog caches.
/// </summary>
[Trait("OS", "Shared")]
public sealed class EpicScannerTests : IDisposable
{
    private readonly string _root;
    private readonly string _programData;
    private readonly string _eglv2;
    private readonly string _games;

    public EpicScannerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"EpicScannerTest_{Guid.NewGuid():N}");
        _programData = Path.Combine(_root, "ProgramData");
        _eglv2 = Path.Combine(_root, "com.epicgames.eglv2");
        _games = Path.Combine(_root, "Games");
        Directory.CreateDirectory(_games);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string GameDir(string name)
    {
        var dir = Path.Combine(_games, name);
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string J(string path) => path.Replace("\\", "\\\\");

    private void WriteInstallations(params string[] lines)
    {
        Directory.CreateDirectory(_eglv2);
        File.WriteAllLines(Path.Combine(_eglv2, "installations.jsonl"),
            new[] { "{\"version\":1,\"writtenAt\":\"2026-12-06T14:03:45Z\",\"entries\":0}" }.Concat(lines));
    }

    private void WriteLibraryCache(string itemId, string title)
    {
        var dir = Path.Combine(_eglv2, "cache", "prod", "account", "acc1");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "library-cache.json"),
            $"{{\"items\":[{{\"appId\":{{\"namespaceId\":\"ns\",\"itemId\":\"{itemId}\",\"appName\":\"App\"}},\"title\":\"{title}\"}}]}}");
    }

    private void WriteCatalogCache(string itemId, string title)
    {
        var dir = Path.Combine(_eglv2, "cache", "prod");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "catalog-cache.json"),
            $"{{\"items\":{{\"{itemId}\":{{\"item\":{{\"id\":\"{itemId}\",\"title\":\"{title}\"}}}}}},\"schemaVersion\":1}}");
    }

    private void WriteLegacyItem(string displayName, string installDir, string itemId)
    {
        var dir = Path.Combine(_programData, @"Epic\EpicGamesLauncher\Data\Manifests");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, $"{Guid.NewGuid():N}.item"),
            $"{{\"AppCategories\":[\"public\",\"games\"],\"AppName\":\"A\",\"MainGameAppName\":\"A\",\"DisplayName\":\"{displayName}\",\"InstallLocation\":\"{J(installDir)}\",\"CatalogItemId\":\"{itemId}\"}}");
    }

    private Task<List<Game>> Scan() => new EpicScanner(_programData, _eglv2).ScanAsync();

    [Fact]
    public async Task Eglv2_UsesLastRecordPerInstallation_AndTitleFromLibraryCache()
    {
        var dir = GameDir("SUPERHOT");
        WriteInstallations(
            $"{{\"installationId\":\"I1\",\"complete\":false,\"dir\":\"{J(dir)}\",\"itemId\":\"item1\",\"artifactId\":\"Dory\"}}",
            $"{{\"installationId\":\"I1\",\"complete\":true,\"dir\":\"{J(dir)}\",\"itemId\":\"item1\",\"artifactId\":\"Dory\"}}");
        WriteLibraryCache("item1", "SUPERHOT");

        var games = await Scan();

        games.Should().ContainSingle();
        games[0].Name.Should().Be("SUPERHOT");
        games[0].InstallPath.Should().Be(dir);
        games[0].AppId.Should().Be("item1");
        games[0].Platform.Should().Be(GamePlatform.Epic);
    }

    [Fact]
    public async Task Eglv2_SkipsIncompleteAndMissingDirectories()
    {
        var downloading = GameDir("Downloading");
        WriteInstallations(
            $"{{\"installationId\":\"I1\",\"complete\":true,\"dir\":\"{J(downloading)}\",\"itemId\":\"a\"}}",
            $"{{\"installationId\":\"I1\",\"complete\":false,\"dir\":\"{J(downloading)}\",\"itemId\":\"a\"}}",
            $"{{\"installationId\":\"I2\",\"complete\":true,\"dir\":\"{J(Path.Combine(_games, "Gone"))}\",\"itemId\":\"b\"}}",
            "not json at all");

        (await Scan()).Should().BeEmpty();
    }

    [Fact]
    public async Task Eglv2_FallsBackToCatalogTitle_ThenFolderName()
    {
        var fromCatalog = GameDir("SR");
        var noTitle = GameDir("Some Game Folder");
        WriteInstallations(
            $"{{\"installationId\":\"I1\",\"complete\":true,\"dir\":\"{J(fromCatalog)}\",\"itemId\":\"cat1\"}}",
            $"{{\"installationId\":\"I2\",\"complete\":true,\"dir\":\"{J(noTitle)}\",\"itemId\":\"unknown\"}}");
        WriteCatalogCache("cat1", "Slime Rancher");

        var games = await Scan();

        games.Select(g => g.Name).Should().BeEquivalentTo("Slime Rancher", "Some Game Folder");
    }

    [Fact]
    public async Task BothLaunchers_SameInstallPath_ListedOnce()
    {
        var dir = GameDir("Shared");
        WriteLegacyItem("Shared Game", dir, "item1");
        WriteInstallations($"{{\"installationId\":\"I1\",\"complete\":true,\"dir\":\"{J(dir)}\\\\\",\"itemId\":\"item1\"}}");

        var games = await Scan();

        games.Should().ContainSingle().Which.Name.Should().Be("Shared Game");
    }

    [Fact]
    public async Task NoLauncherData_ReturnsEmpty()
    {
        (await Scan()).Should().BeEmpty();
    }
}
