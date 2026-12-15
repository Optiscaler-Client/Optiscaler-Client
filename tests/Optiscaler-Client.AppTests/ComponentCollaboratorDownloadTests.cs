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

using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using OptiscalerClient.Services;
using OptiscalerClient.Services.Components;
using Xunit;

namespace OptiscalerClient.AppTests;

/// <summary>
/// Drives component downloads through the real facade while the transport is a deterministic
/// in-memory handler. Covers a published checksum, a release with no published checksum, and a
/// malicious archive that must not escape the extraction directory.
/// </summary>
public sealed class ComponentCollaboratorDownloadTests
{
    private const string PatchApi = "https://api.github.com/repos/optiscaler/OptiPatcher/releases/tags/v1.2.3";
    private const string PatchAsset = "https://assets.test/OptiPatcher.asi";
    private const string OptiApi = "https://api.github.com/repos/optiscaler/OptiScaler/releases/tags/v1.0.0";
    private const string EvilAsset = "https://assets.test/evil-optiscaler.zip";

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, Func<HttpResponseMessage>> _routes;

        internal FakeHandler(Dictionary<string, Func<HttpResponseMessage>> routes) => _routes = routes;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri?.ToString() ?? string.Empty;
            if (_routes.TryGetValue(url, out var factory)) return Task.FromResult(factory());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = new StringContent(string.Empty)
            });
        }
    }

    private sealed class CapturingSink : IDiagnosticSink
    {
        internal ConcurrentQueue<string> Messages { get; } = new();

        public void Log(string message) => Messages.Enqueue(message);
        public void Log(Func<string> messageFactory) => Messages.Enqueue(messageFactory());
        internal bool Contains(string fragment) => Messages.Any(m => m.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private static string NewRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "phase3-components-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static ComponentManagementService CreateService(
        string root, HttpClient client, IDiagnosticSink sink)
        => new(new ComponentServiceDependencies
        {
            AppDataRoot = root,
            HttpClientFactory = () => client,
            Diagnostics = sink,
            ConfigStore = new ConfigStore(Path.Combine(root, "config.json")),
        });

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Bytes(byte[] bytes) =>
        new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };

    private static string PatchRelease(string? digest, long size) =>
        $$"""
        {"tag_name":"v1.2.3","assets":[{"name":"OptiPatcher.asi","browser_download_url":"{{PatchAsset}}","size":{{size}}{{ (digest is null ? "" : $",\"digest\":\"sha256:{digest}\"") }} }]}
        """;

    private static byte[] MaliciousArchive()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using (var writer = new StreamWriter(archive.CreateEntry("OptiScaler/nvngx.dll").Open()))
                writer.Write("payload");
            using (var writer = new StreamWriter(archive.CreateEntry(
                "OptiScaler/../../../../../escaped-apptests-phase3.dll").Open()))
                writer.Write("evil");
        }
        return stream.ToArray();
    }

    [Fact]
    public async Task DownloadOptiPatcher_WithPublishedChecksum_CachesVerifiedFile()
    {
        var root = NewRoot();
        try
        {
            var payload = Encoding.UTF8.GetBytes("OptiPatcher payload");
            var hash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
            var sink = new CapturingSink();
            using var client = new HttpClient(new FakeHandler(new()
            {
                [PatchApi] = () => Json(PatchRelease(hash, payload.Length)),
                [PatchAsset] = () => Bytes(payload),
            }));
            var service = CreateService(root, client, sink);

            var path = await service.DownloadOptiPatcherAsync("1.2.3");

            Assert.True(File.Exists(path));
            Assert.Equal(payload, File.ReadAllBytes(path));
            Assert.True(sink.Contains("Checksum verified"));
            Assert.Null(service.LastError);
            Assert.True(service.IsOptiPatcherCached("1.2.3"));
            Assert.Contains("1.2.3", service.GetDownloadedOptiPatcherVersions());
            Assert.Equal(root, service.ConfigStore.ConfigFilePath[..root.Length]);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task DownloadOptiPatcher_WithoutPublishedChecksum_StillCachesFile()
    {
        var root = NewRoot();
        try
        {
            var payload = Encoding.UTF8.GetBytes("No checksum published");
            var sink = new CapturingSink();
            using var client = new HttpClient(new FakeHandler(new()
            {
                [PatchApi] = () => Json(PatchRelease(null, payload.Length)),
                [PatchAsset] = () => Bytes(payload),
            }));
            var service = CreateService(root, client, sink);

            var path = await service.DownloadOptiPatcherAsync("1.2.3");

            Assert.True(File.Exists(path));
            Assert.Equal(payload, File.ReadAllBytes(path));
            Assert.True(sink.Contains("No published checksum"));
            Assert.Null(service.LastError);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task DownloadOptiPatcher_WithWrongPublishedChecksum_DiscardsFile()
    {
        var root = NewRoot();
        try
        {
            var payload = Encoding.UTF8.GetBytes("tampered bytes");
            var sink = new CapturingSink();
            using var client = new HttpClient(new FakeHandler(new()
            {
                [PatchApi] = () => Json(PatchRelease(new string('0', 64), payload.Length)),
                [PatchAsset] = () => Bytes(payload),
            }));
            var service = CreateService(root, client, sink);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.DownloadOptiPatcherAsync("1.2.3"));

            Assert.False(service.IsOptiPatcherCached("1.2.3"));
            Assert.Empty(service.GetDownloadedOptiPatcherVersions());
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task DownloadOptiScaler_WithMaliciousArchive_ExtractionStaysInsideCache()
    {
        var root = NewRoot();
        try
        {
            var payload = MaliciousArchive();
            var hash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
            var sink = new CapturingSink();
            var release = $$"""
                {"tag_name":"v1.0.0","assets":[{"name":"evil.zip","browser_download_url":"{{EvilAsset}}","size":{{payload.Length}},"digest":"sha256:{{hash}}"}]}
                """;
            using var client = new HttpClient(new FakeHandler(new()
            {
                [OptiApi] = () => Json(release),
                [EvilAsset] = () => Bytes(payload),
            }));
            var service = CreateService(root, client, sink);

            await Assert.ThrowsAnyAsync<InvalidOperationException>(
                () => service.DownloadOptiScalerAsync("1.0.0"));

            Assert.False(File.Exists(Path.Combine(root, "escaped-apptests-phase3.dll")));
            Assert.False(File.Exists(Path.Combine(root, "Cache", "escaped-apptests-phase3.dll")));
            Assert.False(File.Exists(Path.Combine(root, "Cache", "OptiScaler", "escaped-apptests-phase3.dll")));
            Assert.False(Directory.Exists(service.GetOptiScalerCachePath("1.0.0")));
            Assert.Null(service.OptiScalerVersion);
            Assert.NotNull(service.LastError);
            Assert.True(sink.Contains("Checksum verified"));
            Assert.False(ComponentManagementService.IsOptiScalerDownloadActive("1.0.0"));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
