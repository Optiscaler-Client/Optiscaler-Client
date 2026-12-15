using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Unit tests for <see cref="SteamScanner"/> that exercise the ValveKeyValue-based
/// parsing of <c>appmanifest_*.acf</c> and <c>libraryfolders.vdf</c> files.
///
/// The internal injectable constructor is used to supply a controlled temp directory,
/// bypassing any registry or filesystem lookups against a real Steam installation.
/// </summary>
[Trait("OS", "Shared")]
public sealed class SteamScannerTests : IDisposable
{
    // ── Temp filesystem ────────────────────────────────────────────────────────────────
    private readonly string _steamRoot;
    private readonly string _steamappsDir;
    private readonly string _commonDir;

    public SteamScannerTests()
    {
        _steamRoot    = Path.Combine(Path.GetTempPath(), $"SteamScannerTest_{Guid.NewGuid():N}");
        _steamappsDir = Path.Combine(_steamRoot, "steamapps");
        _commonDir    = Path.Combine(_steamappsDir, "common");

        Directory.CreateDirectory(_commonDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_steamRoot))
            Directory.Delete(_steamRoot, recursive: true);
    }

    // ── Helpers ────────────────────────────────────────────────────────────────────────
    private void WriteManifest(string fileName, string content)
        => File.WriteAllText(Path.Combine(_steamappsDir, fileName), content);

    private void CreateGameDir(string name)
        => Directory.CreateDirectory(Path.Combine(_commonDir, name));

    private void WriteLibraryFolders(string content)
        => File.WriteAllText(Path.Combine(_steamappsDir, "libraryfolders.vdf"), content);

    // ── Tests ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Scan_WithTypicalManifest_ReturnsCorrectGame()
    {
        CreateGameDir("Cyberpunk2077");
        WriteManifest("appmanifest_2138330.acf", """
            "AppState"
            {
                "appid"       "2138330"
                "name"        "Cyberpunk 2077"
                "installdir"  "Cyberpunk2077"
            }
            """);

        var games = await new SteamScanner(_steamRoot).ScanAsync();

        games.Should().HaveCount(1);
        games[0].AppId.Should().Be("2138330");
        games[0].Name.Should().Be("Cyberpunk 2077");
        games[0].Platform.Should().Be(GamePlatform.Steam);
    }

    [Fact]
    public async Task Scan_WithSpecialCharsInName_ParsesNameCorrectly()
    {
        // Validates that VKV handles names with colons, ampersands, and other
        // characters that could confuse a regex-based parser.
        CreateGameDir("HeroesOfMight");
        WriteManifest("appmanifest_3583820.acf", """
            "AppState"
            {
                "appid"       "3583820"
                "name"        "Heroes of Might & Magic: Olden Era"
                "installdir"  "HeroesOfMight"
            }
            """);

        var games = await new SteamScanner(_steamRoot).ScanAsync();

        games.Should().HaveCount(1);
        games[0].Name.Should().Be("Heroes of Might & Magic: Olden Era");
    }

    [Fact]
    public async Task Scan_WithMissingInstallDir_SkipsManifest()
    {
        // No installdir key → ParseManifest must return null → game is excluded.
        WriteManifest("appmanifest_99999.acf", """
            "AppState"
            {
                "appid"  "99999"
                "name"   "Orphaned Game"
            }
            """);

        var games = await new SteamScanner(_steamRoot).ScanAsync();

        games.Should().BeEmpty("manifests without installdir must be skipped");
    }

    [Fact]
    public async Task Scan_WhenInstallDirDoesNotExist_ExcludesGame()
    {
        // installdir is present in manifest but the actual folder was never created.
        WriteManifest("appmanifest_11111.acf", """
            "AppState"
            {
                "appid"       "11111"
                "name"        "Uninstalled Game"
                "installdir"  "DoesNotExist"
            }
            """);

        var games = await new SteamScanner(_steamRoot).ScanAsync();

        games.Should().BeEmpty("games whose install directory is absent must be excluded");
    }

    [Fact]
    public async Task Scan_WithMissingAppId_FallsBackToManifestFilename()
    {
        CreateGameDir("SomeGame");
        WriteManifest("appmanifest_77777.acf", """
            "AppState"
            {
                "name"        "Some Game Without AppId"
                "installdir"  "SomeGame"
            }
            """);

        var games = await new SteamScanner(_steamRoot).ScanAsync();

        games.Should().HaveCount(1);
        games[0].AppId.Should().Be("77777",
            "the appid must fall back to the numeric part of the manifest filename");
    }

    [Fact]
    public async Task Scan_WithMissingName_FallsBackToUnknownGame()
    {
        CreateGameDir("NamelessGame");
        WriteManifest("appmanifest_55555.acf", """
            "AppState"
            {
                "appid"       "55555"
                "installdir"  "NamelessGame"
            }
            """);

        var games = await new SteamScanner(_steamRoot).ScanAsync();

        games.Should().HaveCount(1);
        games[0].Name.Should().Be("Unknown Game");
    }

    [Fact]
    public async Task Scan_WithMultipleManifests_ReturnsAllGames()
    {
        var fixtures = new[]
        {
            ("appmanifest_100.acf", "GameAlpha", "DirAlpha"),
            ("appmanifest_200.acf", "GameBeta",  "DirBeta"),
            ("appmanifest_300.acf", "GameGamma", "DirGamma"),
        };

        foreach (var (file, name, dir) in fixtures)
        {
            CreateGameDir(dir);
            WriteManifest(file, $$"""
                "AppState"
                {
                    "name"        "{{name}}"
                    "installdir"  "{{dir}}"
                }
                """);
        }

        var games = await new SteamScanner(_steamRoot).ScanAsync();

        games.Should().HaveCount(3);
        games.Select(g => g.Name).Should().BeEquivalentTo(["GameAlpha", "GameBeta", "GameGamma"]);
    }

    [Fact]
    public async Task Scan_WithLibraryFoldersVdf_IncludesGamesFromSecondaryLibrary()
    {
        // ── Primary library game ────────────────────────────────────────────────────
        CreateGameDir("PrimaryGame");
        WriteManifest("appmanifest_1001.acf", """
            "AppState"
            {
                "appid"       "1001"
                "name"        "Primary Game"
                "installdir"  "PrimaryGame"
            }
            """);

        // ── Secondary library ───────────────────────────────────────────────────────
        var secondaryRoot      = Path.Combine(_steamRoot, "SecondaryLibrary");
        var secondarySteamapps = Path.Combine(secondaryRoot, "steamapps");
        var secondaryCommon    = Path.Combine(secondarySteamapps, "common", "SecondaryGame");
        Directory.CreateDirectory(secondaryCommon);
        File.WriteAllText(Path.Combine(secondarySteamapps, "appmanifest_2001.acf"), """
            "AppState"
            {
                "appid"       "2001"
                "name"        "Secondary Game"
                "installdir"  "SecondaryGame"
            }
            """);

        // Paths in VDF must use double-backslashes on Windows (HasEscapeSequences=true).
        var escapedSecondaryPath = secondaryRoot.Replace("\\", "\\\\");
        WriteLibraryFolders($$"""
            "libraryfolders"
            {
                "1"
                {
                    "path"    "{{escapedSecondaryPath}}"
                }
            }
            """);

        var games = await new SteamScanner(_steamRoot).ScanAsync();

        games.Should().HaveCount(2);
        games.Select(g => g.Name).Should().BeEquivalentTo(["Primary Game", "Secondary Game"]);
    }
}
