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

using System.IO.Compression;
using System.Text;
using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Unit tests for <see cref="ItchScanner"/>. The injectable constructor supplies a temp install
/// location so the tests never depend on an itch.io installation on the machine.
/// </summary>
[Trait("OS", "Shared")]
public sealed class ItchScannerTests : IDisposable
{
    private readonly TempDirectoryFixture _fixture = new("itch-scanner");

    private string _root => _fixture.Root;
    private string _installLocation => Path.Combine(_root, "apps");

    public ItchScannerTests()
    {
        Directory.CreateDirectory(_installLocation);
    }

    public void Dispose() => _fixture.Dispose();

    private string CreateGameFolder(string folderName, bool withExecutable = true)
    {
        var folder = Path.Combine(_installLocation, folderName);
        Directory.CreateDirectory(Path.Combine(folder, ".itch"));
        if (withExecutable)
            File.WriteAllText(Path.Combine(folder, Path.GetFileName(folderName) + ".exe"), "");
        return folder;
    }

    private static void WriteNewReceipt(string gameFolder, string json)
    {
        var receiptPath = Path.Combine(gameFolder, ".itch", "receipt.json.gz");
        using var file = File.Create(receiptPath);
        using var gzip = new GZipStream(file, CompressionLevel.Optimal);
        var bytes = Encoding.UTF8.GetBytes(json);
        gzip.Write(bytes, 0, bytes.Length);
    }

    private Task<List<Game>> Scan() => new ItchScanner([_installLocation]).ScanAsync();

    [Fact]
    public async Task NewReceipt_ProvidesTitleIdAndPlatform()
    {
        var folder = CreateGameFolder("overland");
        WriteNewReceipt(folder, """{"game":{"id":42,"title":"Overland"},"files":["overland.exe"]}""");

        var games = await Scan();

        var game = games.Should().ContainSingle().Subject;
        game.Name.Should().Be("Overland");
        game.AppId.Should().Be("itch:42");
        game.Platform.Should().Be(GamePlatform.Itch);
        game.InstallPath.Should().Be(folder);
    }

    [Fact]
    public async Task LegacyReceipt_UsesFolderNameWhenTitleIsMissing()
    {
        var folder = CreateGameFolder("cool_game-2");
        File.WriteAllText(Path.Combine(folder, ".itch", "receipt.json"),
            """{"cave":{"id":"cave-1","gameId":77,"uploadId":1},"files":["game.exe"]}""");

        var games = await Scan();

        var game = games.Should().ContainSingle().Subject;
        game.Name.Should().Be("Cool Game 2");
        game.AppId.Should().Be("itch:77");
    }

    [Fact]
    public async Task SkipsStagingFoldersNativeGamesAndFoldersWithoutMetadata()
    {
        // Real Windows game.
        var real = CreateGameFolder("overland");
        WriteNewReceipt(real, """{"game":{"id":1,"title":"Overland"}}""");

        // Staging folder the app uses for in-progress installs.
        var staging = CreateGameFolder("downloads/quick-fox-jumps");
        WriteNewReceipt(staging, """{"game":{"id":2,"title":"Downloading"}}""");

        // Native Linux build: no .exe for OptiScaler to inject into.
        CreateGameFolder("native-linux-game", withExecutable: false);

        // Plain folder without .itch metadata.
        var unrelated = Path.Combine(_installLocation, "unrelated");
        Directory.CreateDirectory(unrelated);
        File.WriteAllText(Path.Combine(unrelated, "unrelated.exe"), "");

        var games = await Scan();

        games.Should().ContainSingle().Which.Name.Should().Be("Overland");
    }

    [Fact]
    public async Task CorruptReceipt_FallsBackToFolderName()
    {
        var folder = CreateGameFolder("my_game");
        File.WriteAllText(Path.Combine(folder, ".itch", "receipt.json.gz"), "not gzip data");

        var games = await Scan();

        var game = games.Should().ContainSingle().Subject;
        game.Name.Should().Be("My Game");
        game.AppId.Should().Be("itch:my_game");
    }

    [Fact]
    public async Task SameInstallLocationTwice_DoesNotDuplicateGames()
    {
        var folder = CreateGameFolder("overland");
        WriteNewReceipt(folder, """{"game":{"id":42,"title":"Overland"}}""");

        var games = await new ItchScanner([_installLocation, _installLocation]).ScanAsync();

        games.Should().ContainSingle();
    }

    [Fact]
    public async Task MissingInstallLocation_IsIgnored()
    {
        var games = await new ItchScanner([Path.Combine(_root, "does-not-exist")]).ScanAsync();

        games.Should().BeEmpty();
    }

    [Fact]
    public void PlatformScannerProvider_RegistersItchScannerAndItsToggle()
    {
        var registrations = PlatformServiceFactory.CreateScannerProvider().GetScanners();

        var registration = registrations.Should().ContainSingle(r => r.Descriptor.Key == "Itch").Subject;
        registration.Scanner.Should().BeOfType<ItchScanner>();
        registration.Descriptor.IsEnabled(new ScanSourcesConfig { ScanItch = false }).Should().BeFalse();
    }
}
