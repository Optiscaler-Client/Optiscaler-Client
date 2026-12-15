using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class AssetConfigLoaderTests
{
    private static string NewBase() =>
        Path.Combine(Path.GetTempPath(), "optic-assets-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void TryRead_ReturnsBundledConfigContent()
    {
        var baseDir = NewBase();
        var configDir = Path.Combine(baseDir, "assets", "configs");
        Directory.CreateDirectory(configDir);
        try
        {
            File.WriteAllText(Path.Combine(configDir, "help-pages.json"), "{\"pages\":[]}");

            var loader = new AssetConfigLoader(baseDir);

            Assert.True(loader.TryRead("help-pages.json", out var content));
            Assert.Equal("{\"pages\":[]}", content);
            Assert.Equal(content, loader.Read("help-pages.json"));
        }
        finally
        {
            Directory.Delete(baseDir, recursive: true);
        }
    }

    [Fact]
    public void TryRead_MissingAssetReturnsSafeDefault()
    {
        var loader = new AssetConfigLoader(NewBase());

        Assert.False(loader.TryRead("missing.json", out var content));
        Assert.Equal(string.Empty, content);
        Assert.Null(loader.Read("missing.json"));
    }

    [Fact]
    public void TryRead_CorruptAssetReturnsSafeDefault()
    {
        var loader = new AssetConfigLoader(NewBase(), readAllText: _ => throw new InvalidOperationException("bad encoding"));

        Assert.False(loader.TryRead("corrupt.json", out var content));
        Assert.Equal(string.Empty, content);
    }

    [Theory]
    [InlineData("sub/../help-pages.json")]
    [InlineData("..\\help-pages.json")]
    [InlineData("/etc/passwd")]
    [InlineData("")]
    public void TryRead_RejectsAnythingButAPlainFileName(string name)
    {
        var loader = new AssetConfigLoader(NewBase());

        Assert.False(loader.TryRead(name, out _));
    }
}
