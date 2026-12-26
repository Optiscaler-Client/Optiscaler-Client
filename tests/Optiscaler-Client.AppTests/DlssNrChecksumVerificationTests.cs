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

using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using OptiscalerClient.Services;
using OptiscalerClient.Services.DlssNr;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests;

/// <summary>Exercises the shared downloader's checksum gate with a stubbed HTTP transport: a
/// verified file becomes cached, a rejected one never does, and each policy's checksum source is
/// actually consulted.</summary>
public class DlssNrChecksumVerificationTests
{
    private sealed class StubCatalog : IReleaseCatalog
    {
        public List<DlssNrOnAmdRelease> Releases { get; } = new();

        public Task<List<DlssNrOnAmdRelease>> GetReleasesAsync(bool forceRefresh = false)
            => Task.FromResult(Releases);
    }

    private static string Sha256Of(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static HttpResponseMessage Ok(string content) =>
        new(HttpStatusCode.OK) { Content = new StringContent(content) };

    private static HttpResponseMessage Ok(byte[] content) =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };

    [Fact]
    public void VerifyChecksum_AcceptsMatch_AndThrowsOnMismatch()
    {
        var root = Path.Combine(Path.GetTempPath(), "dlssnr-verify-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var path = Path.Combine(root, "setup.exe");
            var bytes = Encoding.UTF8.GetBytes("verified payload");
            File.WriteAllBytes(path, bytes);

            ReleaseDownloader.VerifyChecksum(path, Sha256Of(bytes), "setup.exe");

            var ex = Assert.Throws<InvalidOperationException>(
                () => ReleaseDownloader.VerifyChecksum(path, new string('0', 64), "setup.exe"));
            Assert.Contains("setup.exe", ex.Message);
            Assert.Contains("expected", ex.Message);
            Assert.Contains("Discarded", ex.Message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Download_CachesVerifiedBytes_AndRemovesSiblingTemp()
    {
        var root = Path.Combine(Path.GetTempPath(), "dlssnr-download-" + Guid.NewGuid().ToString("N"));
        var cacheDir = Path.Combine(root, "cache");
        Directory.CreateDirectory(cacheDir);
        try
        {
            const string url = "https://example.test/setup.exe";
            var bytes = Encoding.UTF8.GetBytes("release payload");
            var handler = new FakeHttpHandler();
            handler.Add(url, () => Ok(bytes));
            using var client = new HttpClient(handler);

            var catalog = new StubCatalog();
            catalog.Releases.Add(new DlssNrOnAmdRelease("1.2.3", url, "dlssnr_on_amd_setup.exe", Sha256Of(bytes)));
            var downloader = new ReleaseDownloader(catalog, new DlssNrOnAmdReleasePolicy(),
                () => client, NullDiagnosticSink.Instance, cacheDir);

            var path = await downloader.DownloadAsync("1.2.3");

            Assert.Equal(Path.Combine(cacheDir, "1.2.3", "dlssnr_on_amd_setup.exe"), path);
            Assert.Equal(bytes, File.ReadAllBytes(path));
            Assert.False(File.Exists(path + ".download"));
            Assert.True(downloader.IsCached("1.2.3"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Download_RejectsHashMismatch_WithoutCachingOrLeavingATempFile()
    {
        var root = Path.Combine(Path.GetTempPath(), "dlssnr-mismatch-" + Guid.NewGuid().ToString("N"));
        var cacheDir = Path.Combine(root, "cache");
        Directory.CreateDirectory(cacheDir);
        try
        {
            const string url = "https://example.test/setup.exe";
            var handler = new FakeHttpHandler();
            handler.Add(url, () => Ok(Encoding.UTF8.GetBytes("tampered payload")));
            using var client = new HttpClient(handler);

            var catalog = new StubCatalog();
            catalog.Releases.Add(new DlssNrOnAmdRelease("2.0.0", url, "dlssnr_on_amd_setup.exe", new string('0', 64)));
            var downloader = new ReleaseDownloader(catalog, new DlssNrOnAmdReleasePolicy(),
                () => client, NullDiagnosticSink.Instance, cacheDir);

            await Assert.ThrowsAsync<InvalidOperationException>(() => downloader.DownloadAsync("2.0.0"));

            var cached = Path.Combine(cacheDir, "2.0.0", "dlssnr_on_amd_setup.exe");
            Assert.False(File.Exists(cached));
            Assert.False(File.Exists(cached + ".download"));
            Assert.False(downloader.IsCached("2.0.0"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task LinuxPolicy_ResolvesSidecarChecksum_BeforeCachingTheTar()
    {
        var root = Path.Combine(Path.GetTempPath(), "dlssnr-sidecar-" + Guid.NewGuid().ToString("N"));
        var cacheDir = Path.Combine(root, "cache");
        Directory.CreateDirectory(cacheDir);
        try
        {
            const string tagUrl = "https://api.github.com/repos/bulacha3/DLSS-NR-on-AMD-Linux/releases/tags/0.3.9";
            const string sidecarUrl = "https://example.test/fork.tar.gz.sha256";
            const string tarUrl = "https://example.test/fork.tar.gz";
            var bytes = Encoding.UTF8.GetBytes("tar payload");
            var hash = Sha256Of(bytes);

            var handler = new FakeHttpHandler();
            handler.Add(tagUrl, () => Ok($$"""
                {"assets":[{"name":"dlssnr-linux-portable.tar.gz","browser_download_url":"{{tarUrl}}"},
                {"name":"dlssnr-linux-portable.tar.gz.sha256","browser_download_url":"{{sidecarUrl}}"}]}
                """));
            handler.Add(sidecarUrl, () => Ok($"{hash}  dlssnr-linux-portable.tar.gz\n"));
            handler.Add(tarUrl, () => Ok(bytes));
            using var client = new HttpClient(handler);

            var catalog = new StubCatalog();
            catalog.Releases.Add(new DlssNrOnAmdRelease("0.3.9", tarUrl, "dlssnr-linux-portable.tar.gz", null));
            var downloader = new ReleaseDownloader(catalog, new DlssNrLinuxReleasePolicy(),
                () => client, NullDiagnosticSink.Instance, cacheDir);

            var path = await downloader.DownloadAsync("0.3.9");

            Assert.True(File.Exists(path));
            Assert.Equal(bytes, File.ReadAllBytes(path));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task DanielPolicy_ResolvesSumsFileChecksum_FromEitherTagPrefix()
    {
        var root = Path.Combine(Path.GetTempPath(), "dlssnr-sums-" + Guid.NewGuid().ToString("N"));
        var cacheDir = Path.Combine(root, "cache");
        Directory.CreateDirectory(cacheDir);
        try
        {
            const string sumsUrl = "https://example.test/checksums.txt";
            const string exeUrl = "https://example.test/setup.exe";
            var bytes = Encoding.UTF8.GetBytes("sums payload");
            var hash = Sha256Of(bytes);
            const string asset = "dlssnr_on_amd_setup.exe";
            var tags = $$"""
                {"assets":[{"name":"checksums.txt","browser_download_url":"{{sumsUrl}}"}]}
                """;

            var handler = new FakeHttpHandler();
            handler.Add("https://api.github.com/repos/danielblnc/DLSS-NR-on-AMD/releases/tags/v1.0", () => Ok(tags));
            handler.Add("https://api.github.com/repos/danielblnc/DLSS-NR-on-AMD/releases/tags/1.0", () => Ok(tags));
            handler.Add(sumsUrl, () => Ok($"{hash} *{asset}\n"));
            handler.Add(exeUrl, () => Ok(bytes));
            using var client = new HttpClient(handler);

            var catalog = new StubCatalog();
            catalog.Releases.Add(new DlssNrOnAmdRelease("1.0", exeUrl, asset, null));
            var downloader = new ReleaseDownloader(catalog, new DlssNrOnAmdReleasePolicy(),
                () => client, NullDiagnosticSink.Instance, cacheDir);

            var path = await downloader.DownloadAsync("1.0");

            Assert.Equal(bytes, File.ReadAllBytes(path));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("../sibling")]
    [InlineData("a/b")]
    public void CachePath_RejectsTraversalAndBlankVersions(string version)
    {
        var root = Path.Combine(Path.GetTempPath(), "dlssnr-version-" + Guid.NewGuid().ToString("N"));
        var cacheDir = Path.Combine(root, "cache");
        Directory.CreateDirectory(cacheDir);
        try
        {
            var downloader = new ReleaseDownloader(new StubCatalog(), new DlssNrOnAmdReleasePolicy(),
                () => new HttpClient(), NullDiagnosticSink.Instance, cacheDir);

            Assert.Throws<ArgumentException>(() => downloader.GetCachePath(version));
            Assert.Throws<ArgumentException>(() => downloader.DeleteCache(version));
            Assert.True(Directory.Exists(cacheDir));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
