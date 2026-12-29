using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class SafePathTests
{
    [Fact]
    public void ResolveUnderRoot_AcceptsNestedRelativePath()
    {
        var root = Path.Combine(Path.GetTempPath(), "optiscaler-test-root");
        var result = SafePath.ResolveUnderRoot(root, "plugins/OptiPatcher.asi");

        Assert.Equal(Path.GetFullPath(Path.Combine(root, "plugins", "OptiPatcher.asi")), result);
    }

    [Fact]
    public void ResolveUnderRoot_RejectsParentTraversal()
    {
        var root = Path.Combine(Path.GetTempPath(), "optiscaler-test-root");

        Assert.Throws<ArgumentException>(() => SafePath.ResolveUnderRoot(root, ".." + Path.DirectorySeparatorChar + "evil.dll"));
        Assert.Throws<ArgumentException>(() => SafePath.ResolveUnderRoot(root, "sub/../../evil.dll"));
    }

    [Fact]
    public void ResolveUnderRoot_RejectsRootedPath()
    {
        var root = Path.Combine(Path.GetTempPath(), "optiscaler-test-root");

        Assert.Throws<ArgumentException>(() => SafePath.ResolveUnderRoot(root, Path.Combine(Path.GetPathRoot(root)!, "etc", "passwd")));
    }

    [Fact]
    public void TryResolveUnderRoot_ReturnsFalseForUnsafePath()
    {
        var root = Path.Combine(Path.GetTempPath(), "optiscaler-test-root");

        Assert.False(SafePath.TryResolveUnderRoot(root, "../escape", out var resolved));
        Assert.Null(resolved);
    }

    [Fact]
    public void ResolveUnderRoot_HandlesDriveOrFilesystemRoot()
    {
        var root = Path.GetPathRoot(Path.GetTempPath())!;
        var expected = Path.GetFullPath(Path.Combine(root, "optiscaler-test-root-file.dll"));

        Assert.Equal(expected, SafePath.ResolveUnderRoot(root, "optiscaler-test-root-file.dll"));
        Assert.True(SafePath.IsUnderRoot(root, expected));
    }

    [Fact]
    public void ResolveUnderRoot_AcceptsRootWithTrailingSeparator()
    {
        var root = Path.Combine(Path.GetTempPath(), "optic-trailing-separator");
        var result = SafePath.ResolveUnderRoot(root + Path.DirectorySeparatorChar, "sub/a.dll");

        Assert.Equal(Path.GetFullPath(Path.Combine(root, "sub", "a.dll")), result);
    }

    [Fact]
    public void IsUnderRoot_RejectsSiblingDirectoryWithSharedPrefix()
    {
        var root = Path.Combine(Path.GetTempPath(), "optic-games");
        var sibling = root + "-evil" + Path.DirectorySeparatorChar + "game.exe";

        Assert.False(SafePath.IsUnderRoot(root, sibling));
        Assert.True(SafePath.IsUnderRoot(root, Path.Combine(root, "game.exe")));
    }

    [Theory]
    [InlineData("plugins/OptiPatcher.asi", true)]
    [InlineData("../evil.dll", false)]
    [InlineData("sub/../../evil.dll", false)]
    [InlineData("..\\evil.dll", false)] // Windows-style traversal from a foreign manifest
    [InlineData("sub/..", false)] // resolves to the root itself
    [InlineData(".", false)]
    [InlineData("a/b/..", false)]
    [InlineData("", false)]
    public void IsSafeRelativePath_AcceptsOnlyContainedRelativePaths(string path, bool expected)
        => Assert.Equal(expected, SafePath.IsSafeRelativePath(path));

    [Theory]
    [InlineData("v1.2", "v1.2")]
    [InlineData("release/../../evil", "release_.._.._evil")]
    [InlineData("..", "unknown")]
    [InlineData("   ", "unknown")]
    public void SanitizeSegment_NeutralizesSeparatorsAndTraversalSegments(string value, string expected)
        => Assert.Equal(expected, SafePath.SanitizeSegment(value));

    [PlatformFact(TestPlatform.Unix, "Creating symlinks can require elevated rights on Windows.")]
    public void TryResolveUnderRootWithoutLinks_RejectsLinkBelowRoot()
    {
        using var fixture = new TempDirectoryFixture("nolink");
        var root = Path.Combine(fixture.Root, "root");
        Directory.CreateDirectory(root);
        var outsideFile = Path.Combine(fixture.Root, "outside.dll");
        File.WriteAllText(outsideFile, "outside");
        var linkPath = Path.Combine(root, "link.dll");

        File.CreateSymbolicLink(linkPath, outsideFile);

        Assert.True(SafePath.TryResolveUnderRoot(root, "link.dll", out _));
        Assert.False(SafePath.TryResolveUnderRootWithoutLinks(root, "link.dll", out var resolved));
        Assert.Null(resolved);
        Assert.True(SafePath.TryResolveUnderRootWithoutLinks(root, "nested/file.dll", out _));
    }

    [Fact]
    public void IsUnderRoot_UsesPlatformPathRules()
    {
        var root = Path.Combine(Path.GetTempPath(), "optiscaler-test-root");
        var inside = Path.GetFullPath(Path.Combine(root, "files", "a.dll"));
        var outside = Path.GetFullPath(Path.Combine(root, "..", "other", "a.dll"));

        Assert.True(SafePath.IsUnderRoot(root, inside));
        Assert.False(SafePath.IsUnderRoot(root, outside));
    }
}
