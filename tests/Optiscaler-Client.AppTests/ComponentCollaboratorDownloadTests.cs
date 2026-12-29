// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using OptiscalerClient.Services;
using OptiscalerClient.Services.Components;
using OptiscalerClient.Tests;
using Xunit;
using static OptiscalerClient.Tests.TestHttp;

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

    private static ComponentManagementService CreateService(
        string root, HttpClient client, IDiagnosticSink sink)
        => new(new ComponentServiceDependencies
        {
            AppDataRoot = root,
            HttpClientFactory = () => client,
            Diagnostics = sink,
            ConfigStore = new ConfigStore(Path.Combine(root, "config.json")),
        });

    private static string PatchRelease(string? digest, long size) =>
        $$"""
        {"tag_name":"v1.2.3","assets":[{"name":"OptiPatcher.asi","browser_download_url":"{{PatchAsset}}","size":{{size}}{{(digest is null ? "" : $",\"digest\":\"sha256:{digest}\"")}} }]}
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
        using var fixture = new TempDirectoryFixture("phase3-components");
        var root = fixture.Root;
        var payload = Encoding.UTF8.GetBytes("OptiPatcher payload");
        var hash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        var sink = new CapturingDiagnosticSink();
        using var client = new HttpClient(new FakeHttpHandler(
            (PatchApi, () => Json(PatchRelease(hash, payload.Length))),
            (PatchAsset, () => Bytes(payload))));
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

    [Fact]
    public async Task DownloadOptiPatcher_WithoutPublishedChecksum_RefusesUnverifiedFile()
    {
        using var fixture = new TempDirectoryFixture("phase3-components");
        var root = fixture.Root;
        var payload = Encoding.UTF8.GetBytes("No checksum published");
        var sink = new CapturingDiagnosticSink();
        using var client = new HttpClient(new FakeHttpHandler(
            (PatchApi, () => Json(PatchRelease(null, payload.Length))),
            (PatchAsset, () => Bytes(payload))));
        var service = CreateService(root, client, sink);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.DownloadOptiPatcherAsync("1.2.3"));

        Assert.False(service.IsOptiPatcherCached("1.2.3"));
        Assert.True(sink.Contains("No published checksum"));
    }

    [Fact]
    public async Task DownloadOptiPatcher_WithWrongPublishedChecksum_DiscardsFile()
    {
        using var fixture = new TempDirectoryFixture("phase3-components");
        var root = fixture.Root;
        var payload = Encoding.UTF8.GetBytes("tampered bytes");
        var sink = new CapturingDiagnosticSink();
        using var client = new HttpClient(new FakeHttpHandler(
            (PatchApi, () => Json(PatchRelease(new string('0', 64), payload.Length))),
            (PatchAsset, () => Bytes(payload))));
        var service = CreateService(root, client, sink);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.DownloadOptiPatcherAsync("1.2.3"));

        Assert.False(service.IsOptiPatcherCached("1.2.3"));
        Assert.Empty(service.GetDownloadedOptiPatcherVersions());
    }

    [Fact]
    public async Task DownloadOptiScaler_WithMaliciousArchive_ExtractionStaysInsideCache()
    {
        using var fixture = new TempDirectoryFixture("phase3-components");
        var root = fixture.Root;
        var payload = MaliciousArchive();
        var hash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();
        var sink = new CapturingDiagnosticSink();
        var release = $$"""
            {"tag_name":"v1.0.0","assets":[{"name":"evil.zip","browser_download_url":"{{EvilAsset}}","size":{{payload.Length}},"digest":"sha256:{{hash}}"}]}
            """;
        using var client = new HttpClient(new FakeHttpHandler(
            (OptiApi, () => Json(release)),
            (EvilAsset, () => Bytes(payload))));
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
}
