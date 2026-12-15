using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class PathContainmentTests
{
    private static string Root => Path.Combine(Path.GetTempPath(), "optic-containment-root");

    [Fact]
    public void IsUnderRoot_AllowsRootOnlyWhenRequested()
    {
        var inside = Path.Combine(Root, "sub", "file.dll");
        var sibling = Root + "-evil" + Path.DirectorySeparatorChar + "file.dll";

        Assert.True(PathContainment.IsUnderRoot(Root, Root));
        Assert.False(PathContainment.IsUnderRoot(Root, Root, allowRoot: false));
        Assert.True(PathContainment.IsUnderRoot(Root, inside));
        Assert.False(PathContainment.IsUnderRoot(Root, sibling));
    }

    [Fact]
    public void ResolveUnderRoot_RejectsRootedAndEscapingInputs()
    {
        Assert.Throws<ArgumentException>(() => PathContainment.ResolveUnderRoot(Root, "../evil.dll"));
        Assert.Throws<ArgumentException>(() => PathContainment.ResolveUnderRoot(Root, "sub/../../evil.dll"));
        Assert.Throws<ArgumentException>(() =>
            PathContainment.ResolveUnderRoot(Root, Path.Combine(Path.GetPathRoot(Root)!, "etc", "passwd")));
        Assert.Throws<ArgumentException>(() => PathContainment.ResolveUnderRoot(Root, "." , allowRoot: false));
    }

    [Fact]
    public void ResolveUnderRoot_UsesPlatformComparison()
    {
        var inside = Path.GetFullPath(Path.Combine(Root, "OptiScaler", "nvngx.dll"));
        // On Windows the root's case variant is the same directory; elsewhere it is a sibling.
        var caseVariantRoot = OperatingSystem.IsWindows() ? Root.ToUpperInvariant() : Root + "x";

        Assert.Equal(inside, PathContainment.ResolveUnderRoot(Root, "OptiScaler/nvngx.dll"));
        Assert.Equal(OperatingSystem.IsWindows(), PathContainment.IsUnderRoot(caseVariantRoot, inside));
    }

    [Theory]
    [InlineData("v1.2", "v1.2")]
    [InlineData("release/../../evil", "release_.._.._evil")]
    [InlineData("..", "unknown")]
    [InlineData("   ", "unknown")]
    public void SanitizeSegment_IsSharedWithSafePath(string value, string expected)
    {
        Assert.Equal(expected, PathContainment.SanitizeSegment(value));
        Assert.Equal(expected, SafePath.SanitizeSegment(value));
    }

    [Fact]
    public void SafePathAndSafeArchivePath_UseTheSameContainmentRules()
    {
        Assert.Equal(PathContainment.Comparison == StringComparison.OrdinalIgnoreCase,
            OperatingSystem.IsWindows());

        var nested = PathContainment.ResolveUnderRoot(Root, "plugins/a.dll");
        Assert.Equal(nested, SafePath.ResolveUnderRoot(Root, "plugins/a.dll"));
        Assert.Equal(nested, SafeArchivePath.Resolve(Root, "plugins/a.dll"));
        Assert.False(SafePath.TryResolveUnderRoot(Root, "../evil.dll", out _));
        Assert.Throws<InvalidOperationException>(() => SafeArchivePath.Resolve(Root, "../evil.dll"));
        Assert.Throws<InvalidOperationException>(() => SafeArchivePath.Resolve(Root, "."));
    }
}
