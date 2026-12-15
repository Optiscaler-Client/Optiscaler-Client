using System.IO.Compression;
using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>Phase 0: every archive entry must go through the single SafeArchivePath guard before
/// it touches disk. These tests exercise the guard with real ZipArchive entry names (including
/// Windows-style separators and a common top-level folder), not just hand-written strings.</summary>
public sealed class Phase0ArchiveExtractionTests : IDisposable
{
    private readonly TempDirectoryFixture _fixture = new("phase0-archive");
    private string _root => _fixture.Root;

    public void Dispose() => _fixture.Dispose();

    private static MemoryStream CreateZip(params string[] entryNames)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in entryNames)
            {
                var entry = archive.CreateEntry(name);
                using var writer = new StreamWriter(entry.Open());
                writer.Write("payload");
            }
        }
        stream.Position = 0;
        return stream;
    }

    [Theory]
    [InlineData("../evil.dll")]
    [InlineData("sub/../../evil.dll")]
    [InlineData("..\\evil.dll")]
    [InlineData("sub\\..\\..\\evil.dll")]
    [InlineData("/etc/passwd")]
    public void ZipSlipEntries_AreRejectedBeforeExtraction(string entryName)
    {
        using var zip = CreateZip(entryName);
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read);

        var entry = Assert.Single(archive.Entries);
        Assert.Throws<InvalidOperationException>(() => SafeArchivePath.Resolve(_root, entry.FullName));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    [Fact]
    public void SafeZipEntry_ResolvesInsideDestinationAndCanBeExtracted()
    {
        using var zip = CreateZip("plugins/nested/OptiPatcher.asi");
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read);

        var entry = Assert.Single(archive.Entries);
        var destination = SafeArchivePath.Resolve(_root, entry.FullName);
        Assert.Equal(Path.GetFullPath(Path.Combine(_root, "plugins", "nested", "OptiPatcher.asi")), destination);

        var parent = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(parent);
        entry.ExtractToFile(destination, overwrite: true);
        Assert.True(File.Exists(destination));
    }

    [Fact]
    public void CommonPrefix_IsStrippedBeforeTraversalCheck()
    {
        using var zip = CreateZip("OptiScaler/plugins/OptiPatcher.asi", "OptiScaler/nvngx.dll");
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read);

        foreach (var entry in archive.Entries)
        {
            Assert.Equal(
                Path.GetFullPath(Path.Combine(_root, entry.FullName["OptiScaler/".Length..])),
                SafeArchivePath.ResolveWithCommonPrefix(_root, entry.FullName, "OptiScaler/"));
        }
    }

    [Theory]
    [InlineData("OptiScaler/../evil.dll")]
    [InlineData("OptiScaler/sub/../../evil.dll")]
    [InlineData("OptiScaler\\..\\evil.dll")]
    public void CommonPrefix_RejectsTraversalAfterStripping(string entryName)
    {
        Assert.Throws<InvalidOperationException>(() =>
            SafeArchivePath.ResolveWithCommonPrefix(_root, entryName, "OptiScaler/"));
    }

    [PlatformFact(TestPlatform.Unix, "NTFS is case-insensitive by design.")]
    public void CommonPrefix_RejectsCaseVariantSiblingOnCaseSensitiveFilesystems()
    {
        using var zip = CreateZip("../OPTISCALER/evil.dll");
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
        var entry = Assert.Single(archive.Entries);

        // The old StartsWith(..., OrdinalIgnoreCase) guard in AmdNrBridgeService accepted this
        // entry and wrote into the sibling folder next to the cache directory on Linux.
        Assert.Throws<InvalidOperationException>(() =>
            SafeArchivePath.ResolveWithCommonPrefix(_root, entry.FullName, ""));
    }

    [Fact]
    public void SafeMoveOfNestedFolder_FailsWhenEntryEscapesRoot()
    {
        // Flattening a top-level folder (the HelixSR/AMD-NR-bridge layout) must not turn an
        // escaping entry into a valid destination just because the prefix was removed.
        var prefix = "AMD-NR-bridge/";
        Assert.Throws<InvalidOperationException>(() =>
            SafeArchivePath.ResolveWithCommonPrefix(_root, "AMD-NR-bridge/../../evil.dll", prefix));
    }
}
