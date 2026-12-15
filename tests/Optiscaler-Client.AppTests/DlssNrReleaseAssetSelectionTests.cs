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

using OptiscalerClient.Services.DlssNr;
using Xunit;

namespace OptiscalerClient.AppTests;

/// <summary>The shared catalog parses one GitHub response per policy; these tests pin each
/// service's asset-selection rules (and the cases where a release must be skipped).</summary>
public class DlssNrReleaseAssetSelectionTests
{
    [Fact]
    public void DanielPolicy_SelectsFirstExe_StripsVPrefix_AndDefersChecksum()
    {
        const string json = """
        [
          {
            "tag_name": "v0.3.4",
            "assets": [
              { "name": "release-notes.txt", "browser_download_url": "https://example.test/notes.txt" },
              { "name": "dlssnr_on_amd_setup.exe", "browser_download_url": "https://example.test/setup.exe" },
              { "name": "second.exe", "browser_download_url": "https://example.test/second.exe" }
            ]
          }
        ]
        """;

        var releases = ReleaseCatalog.ParseReleases(json, new DlssNrOnAmdReleasePolicy());

        var release = Assert.Single(releases);
        Assert.Equal("0.3.4", release.Version);
        Assert.Equal("https://example.test/setup.exe", release.DownloadUrl);
        Assert.Equal("dlssnr_on_amd_setup.exe", release.AssetName);
        Assert.Null(release.Sha256); // fetched at download time, never for the whole list
    }

    [Fact]
    public void DanielPolicy_SkipsReleasesWithoutAnExe()
    {
        const string json = """
        [
          { "tag_name": "v1.0", "assets": [{ "name": "notes.txt", "browser_download_url": "https://example.test/notes" }] },
          { "tag_name": "v0.9", "assets": [{ "name": "mod.exe", "browser_download_url": "https://example.test/mod.exe" }] }
        ]
        """;

        var releases = ReleaseCatalog.ParseReleases(json, new DlssNrOnAmdReleasePolicy());

        var release = Assert.Single(releases);
        Assert.Equal("0.9", release.Version);
    }

    [Fact]
    public void LinuxPolicy_RequiresExactTarName_AndKeepsTheTagVerbatim()
    {
        const string json = """
        [
          {
            "tag_name": "v0.3.9",
            "assets": [
              { "name": "dlssnr-linux-portable.tar.gz.sha256", "browser_download_url": "https://example.test/sidecar" },
              { "name": "dlssnr-linux-portable.tar.gz", "browser_download_url": "https://example.test/fork.tar.gz" }
            ]
          },
          {
            "tag_name": "0.3.8",
            "assets": [
              { "name": "other-portable.tar.gz", "browser_download_url": "https://example.test/other.tar.gz" }
            ]
          }
        ]
        """;

        var releases = ReleaseCatalog.ParseReleases(json, new DlssNrLinuxReleasePolicy());

        var release = Assert.Single(releases);
        Assert.Equal("v0.3.9", release.Version); // Linux tags are deliberately not normalized
        Assert.Equal("https://example.test/fork.tar.gz", release.DownloadUrl);
        Assert.Equal(DlssNrLinuxReleasePolicy.AssetName, release.AssetName);
    }

    [Fact]
    public void BridgePolicy_SkipsDrafts_AndReadsTheChecksumForItsOwnAsset()
    {
        const string hash = "1f32a9b4c5d6e7f8091a2b3c4d5e6f708192a3b4c5d6e7f8091a2b3c4d5e6f70";
        const string json = """
        [
          {
            "tag_name": "v0.4.1",
            "draft": true,
            "body": "SHA-256 of AMD-NR-bridge-0.4.1.zip: 0000000000000000000000000000000000000000000000000000000000000000",
            "assets": [{ "name": "AMD-NR-bridge-0.4.1.zip", "browser_download_url": "https://example.test/draft.zip" }]
          },
          {
            "tag_name": "v0.4.0",
            "body": "SHA-256 of something-else.zip: aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\nSHA-256 of AMD-NR-bridge-0.4.0.zip: 1f32a9b4c5d6e7f8091a2b3c4d5e6f708192a3b4c5d6e7f8091a2b3c4d5e6f70",
            "assets": [
              { "name": "AMD-NR-bridge-0.4.0.zip", "browser_download_url": "https://example.test/bridge.zip" },
              { "name": "legacy-bridge.zip", "browser_download_url": "https://example.test/legacy.zip" }
            ]
          }
        ]
        """;

        var releases = ReleaseCatalog.ParseReleases(json, new AmdNrBridgeReleasePolicy());

        var release = Assert.Single(releases);
        Assert.Equal("0.4.0", release.Version);
        Assert.Equal("https://example.test/bridge.zip", release.DownloadUrl);
        Assert.Equal(hash, release.Sha256);
    }

    [Fact]
    public void AllPolicies_ReturnEmpty_ForNonArrayResponses()
    {
        Assert.Empty(ReleaseCatalog.ParseReleases("{\"message\":\"rate limited\"}", new DlssNrOnAmdReleasePolicy()));
        Assert.Empty(ReleaseCatalog.ParseReleases("{\"message\":\"rate limited\"}", new DlssNrLinuxReleasePolicy()));
        Assert.Empty(ReleaseCatalog.ParseReleases("{\"message\":\"rate limited\"}", new AmdNrBridgeReleasePolicy()));
    }
}
