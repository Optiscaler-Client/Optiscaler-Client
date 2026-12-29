using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class AssetConfigLoaderTests
{
    [Fact]
    public void TryRead_ReturnsBundledConfigContent()
    {
        using var fixture = new TempDirectoryFixture("assets");
        var baseDir = fixture.Root;
        var configDir = Path.Combine(baseDir, "assets", "configs");
        Directory.CreateDirectory(configDir);
        File.WriteAllText(Path.Combine(configDir, "help-pages.json"), "{\"pages\":[]}");

        var loader = new AssetConfigLoader(baseDir);

        Assert.True(loader.TryRead("help-pages.json", out var content));
        Assert.Equal("{\"pages\":[]}", content);
        Assert.Equal(content, loader.Read("help-pages.json"));
    }

    [Fact]
    public void TryRead_MissingAssetReturnsSafeDefault()
    {
        using var fixture = new TempDirectoryFixture("assets");
        var loader = new AssetConfigLoader(fixture.Root);

        Assert.False(loader.TryRead("missing.json", out var content));
        Assert.Equal(string.Empty, content);
        Assert.Null(loader.Read("missing.json"));
    }

    [Fact]
    public void TryRead_CorruptAssetReturnsSafeDefault()
    {
        using var fixture = new TempDirectoryFixture("assets");
        var loader = new AssetConfigLoader(fixture.Root, readAllText: _ => throw new InvalidOperationException("bad encoding"));

        Assert.False(loader.TryRead("corrupt.json", out var content));
        Assert.Equal(string.Empty, content);
    }

    [Fact]
    public void TryRead_UsesInjectedResourceReaderWithoutLooseFiles()
    {
        using var fixture = new TempDirectoryFixture("assets");
        var loader = new AssetConfigLoader(
            fixture.Root,
            readResource: name => name == "help-pages.json" ? "{\"pages\":[]}" : null);

        Assert.True(loader.TryRead("help-pages.json", out var content));
        Assert.Equal("{\"pages\":[]}", content);
        Assert.Null(loader.Read("missing.json"));
    }

    [Fact]
    public void TryRead_RejectsTraversalBeforeCallingResourceReader()
    {
        var called = false;
        var loader = new AssetConfigLoader(readResource: _ => { called = true; return "{}"; });

        Assert.False(loader.TryRead("../help-pages.json", out _));
        Assert.False(called);
    }

    [Theory]
    [InlineData("sub/../help-pages.json")]
    [InlineData("..\\help-pages.json")]
    [InlineData("/etc/passwd")]
    [InlineData("")]
    public void TryRead_RejectsAnythingButAPlainFileName(string name)
    {
        using var fixture = new TempDirectoryFixture("assets");
        var loader = new AssetConfigLoader(fixture.Root);

        Assert.False(loader.TryRead(name, out _));
    }
}
