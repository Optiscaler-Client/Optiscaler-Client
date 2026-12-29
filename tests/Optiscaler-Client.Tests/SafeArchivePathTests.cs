using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public sealed class SafeArchivePathTests
{
    private static string Root => Path.Combine(Path.GetTempPath(), "optic-archive-root");

    [Theory]
    [InlineData("plugins/OptiPatcher.asi")]
    [InlineData("OptiScaler/nvngx.dll")]
    [InlineData("a/b/c/file.dll")]
    public void Resolve_AcceptsNestedRelativePaths(string entry)
        => Assert.Equal(Path.GetFullPath(Path.Combine(Root, entry)), SafeArchivePath.Resolve(Root, entry));

    [Theory]
    [InlineData("../evil.dll")]
    [InlineData("sub/../../evil.dll")]
    [InlineData("..\\evil.dll")]
    public void Resolve_RejectsTraversal(string entry)
        => Assert.Throws<InvalidOperationException>(() => SafeArchivePath.Resolve(Root, entry));

    [Fact]
    public void Resolve_RejectsAbsolutePaths()
    {
        Assert.Throws<InvalidOperationException>(() =>
            SafeArchivePath.Resolve(Root, Path.Combine(Path.GetPathRoot(Root)!, "Windows", "evil.dll")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Resolve_RejectsEmptyEntryNames(string? entry)
        => Assert.Throws<InvalidOperationException>(() => SafeArchivePath.Resolve(Root, entry!));

    [Fact]
    public void Resolve_RejectsEntryThatResolvesToTheRootItself()
        => Assert.Throws<InvalidOperationException>(() => SafeArchivePath.Resolve(Root, "."));

    [Fact]
    public void Resolve_AcceptsRootWithTrailingSeparator()
    {
        var result = SafeArchivePath.Resolve(Root + Path.DirectorySeparatorChar, "file.dll");
        Assert.Equal(Path.GetFullPath(Path.Combine(Root, "file.dll")), result);
    }

    [Fact]
    public void Resolve_KeepsFilesystemRootAbsoluteOnWindows()
    {
        var root = Path.GetPathRoot(Path.GetTempPath())!;
        var result = SafeArchivePath.Resolve(root, "optic-test-file.dll");
        Assert.Equal(Path.GetFullPath(Path.Combine(root, "optic-test-file.dll")), result);
        Assert.True(Path.IsPathFullyQualified(result));
    }

    [PlatformFact(TestPlatform.Unix, "NTFS is intentionally case-insensitive.")]
    public void Resolve_DoesNotTreatCaseVariantSiblingAsInsideOnCaseSensitivePlatforms()
    {
        var root = Path.Combine(Path.GetTempPath(), "optic-case", "OptiScaler");
        // Resolves to a SIBLING of the root that differs only in casing. The old
        // OrdinalIgnoreCase containment check accepted it on Linux.
        Assert.Throws<InvalidOperationException>(() =>
            SafeArchivePath.Resolve(root, Path.Combine("..", "OPTISCALER", "evil.dll")));
    }

    [Fact]
    public void ResolveWithCommonPrefix_StripsPackageFolderAndKeepsNestedFiles()
    {
        var prefix = "OptiScaler" + Path.DirectorySeparatorChar;
        var entry = "OptiScaler/plugins/OptiPatcher.asi";

        Assert.Equal(
            Path.GetFullPath(Path.Combine(Root, "plugins", "OptiPatcher.asi")),
            SafeArchivePath.ResolveWithCommonPrefix(Root, entry, prefix));
    }

    [Fact]
    public void ResolveWithCommonPrefix_RequiresSegmentBoundaryAfterPrefix()
    {
        var dest = Path.GetFullPath(Path.Combine(Root, "OptiScalerEvil", "dxgi.dll"));
        Assert.Equal(dest,
            SafeArchivePath.ResolveWithCommonPrefix(Root, "OptiScalerEvil/dxgi.dll", "OptiScaler"));
    }

    [Theory]
    [InlineData("OptiScaler/../evil.dll")]
    [InlineData("OptiScaler/sub/../../evil.dll")]
    [InlineData("..\\evil.dll")]
    [InlineData("/etc/passwd")]
    public void ResolveWithCommonPrefix_RejectsTraversalAfterStripping(string entry)
    {
        var prefix = "OptiScaler" + Path.DirectorySeparatorChar;
        Assert.Throws<InvalidOperationException>(() =>
            SafeArchivePath.ResolveWithCommonPrefix(Root, entry, prefix));
    }

    [PlatformFact(TestPlatform.Unix, "NTFS is case-insensitive by design.")]
    public void ResolveWithCommonPrefix_RejectsCaseVariantSiblingOnCaseSensitivePlatforms()
    {
        var root = Path.Combine(Path.GetTempPath(), "optic-case", "OptiScaler");
        // Mirrors the custom-import path: the old OrdinalIgnoreCase check let this land
        // in the case-variant sibling directory instead of the cache folder.
        Assert.Throws<InvalidOperationException>(() =>
            SafeArchivePath.ResolveWithCommonPrefix(root, "../OPTISCALER/evil.dll", ""));
    }
}
