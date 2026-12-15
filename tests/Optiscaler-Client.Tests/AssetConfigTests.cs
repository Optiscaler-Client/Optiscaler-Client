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

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>
/// Guards the JSON files shipped with the app. They are copied next to the test assembly by the
/// test project, so a broken or truncated asset fails CI before it reaches a release package.
/// </summary>
public class AssetConfigTests
{
    private static string ConfigDirectory => Path.Combine(AppContext.BaseDirectory, "Config");

    private static JsonDocument Load(string fileName)
    {
        var path = Path.Combine(ConfigDirectory, fileName);
        Assert.True(File.Exists(path), $"Missing bundled config: {fileName}");
        return JsonDocument.Parse(File.ReadAllText(path));
    }

    [Fact]
    public void EveryBundledJsonFileIsValid()
    {
        var files = Directory.GetFiles(ConfigDirectory, "*.json");
        Assert.NotEmpty(files);

        foreach (var file in files)
        {
            try
            {
                using var _ = JsonDocument.Parse(File.ReadAllText(file));
            }
            catch (JsonException ex)
            {
                Assert.Fail($"{Path.GetFileName(file)} is not valid JSON: {ex.Message}");
            }
        }
    }

    [Theory]
    [InlineData("dlss_version_map.json")]
    [InlineData("fsr_version_map.json")]
    [InlineData("xess_version_map.json")]
    public void VersionMapsHaveNonEmptyKeysAndValues(string fileName)
    {
        using var doc = Load(fileName);
        Assert.Equal(JsonValueKind.Object, doc.RootElement.ValueKind);

        foreach (var entry in doc.RootElement.EnumerateObject())
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Name), $"{fileName} has a blank key");
            Assert.Equal(JsonValueKind.String, entry.Value.ValueKind);
            Assert.False(string.IsNullOrWhiteSpace(entry.Value.GetString()), $"{fileName}/{entry.Name} has a blank value");
        }
    }

    [Fact]
    public void DlssgSm86ManifestHasPinnedHashVerifiedBuilds()
    {
        using var doc = Load("dlssg_sm86_manifest.json");
        var root = doc.RootElement;

        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("modVersion").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("commit").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("signerThumbprint").GetString()));

        var builds = root.GetProperty("builds").EnumerateArray().ToArray();
        Assert.NotEmpty(builds);
        foreach (var build in builds)
        {
            Assert.False(string.IsNullOrWhiteSpace(build.GetProperty("id").GetString()));
            var files = build.GetProperty("files").EnumerateArray().ToArray();
            Assert.NotEmpty(files);
            foreach (var file in files)
            {
                var name = file.GetProperty("name").GetString();
                Assert.False(string.IsNullOrWhiteSpace(name));
                Assert.False(string.IsNullOrWhiteSpace(file.GetProperty("path").GetString()), $"{name} has no path");
                var sha = file.GetProperty("sha256").GetString();
                Assert.Equal(64, sha?.Length); // pinned SHA256, not a placeholder
            }
        }
    }

    [Theory]
    [InlineData("profile_editor_schema.json")]
    [InlineData("easy_profile_editor_schema.json")]
    public void ProfileSchemasHaveUniqueSettingKeysAndLabels(string fileName)
    {
        using var doc = Load(fileName);
        var sections = doc.RootElement.GetProperty("Sections").EnumerateArray().ToArray();
        Assert.NotEmpty(sections);

        foreach (var section in sections)
        {
            var sectionName = section.GetProperty("Name").GetString();
            Assert.False(string.IsNullOrWhiteSpace(sectionName));

            // The advanced schema deliberately reuses some keys in different sections, so keys are
            // only required to be unique inside their own section.
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var setting in section.GetProperty("Settings").EnumerateArray())
            {
                var key = setting.GetProperty("Key").GetString();
                Assert.False(string.IsNullOrWhiteSpace(key), $"{fileName}/{sectionName} has a setting without a Key");
                Assert.True(keys.Add(key!), $"{fileName}/{sectionName} has a duplicate setting key: {key}");
                Assert.False(string.IsNullOrWhiteSpace(setting.GetProperty("Label").GetString()),
                    $"{fileName}/{key} has a blank label");
            }
        }
    }

    [Fact]
    public void HelpPagesHaveUniqueIdsAndKnownTitleKeys()
    {
        using var doc = Load("help-pages.json");
        var pages = doc.RootElement.GetProperty("pages").EnumerateArray().ToArray();
        Assert.NotEmpty(pages);

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var page in pages)
        {
            var id = page.GetProperty("id").GetString();
            Assert.False(string.IsNullOrWhiteSpace(id));
            Assert.True(ids.Add(id!), $"Duplicate help page id: {id}");
            Assert.False(string.IsNullOrWhiteSpace(page.GetProperty("titleKey").GetString()));
            Assert.True(page.TryGetProperty("sections", out var sections) &&
                        sections.ValueKind == JsonValueKind.Array && sections.GetArrayLength() > 0,
                $"Help page '{id}' has no sections");
        }
    }

    [Fact]
    public void AppConfigDeclaresEveryDownloadRepository()
    {
        using var doc = Load("config.json");
        var root = doc.RootElement;

        string[] repositories =
        [
            "App", "OptiScaler", "OptiPatcher", "XeFGUnlock", "OptiScalerBetas",
            "OptiScalerNightly", "Streamline", "OptiScalerExtras", "OptiScalerExtrasFp8",
            "Fakenvapi", "HelixSR", "NukemFG", "DlssEnablerMirror"
        ];

        foreach (var name in repositories)
        {
            var repo = root.GetProperty(name);
            Assert.False(string.IsNullOrWhiteSpace(repo.GetProperty("RepoOwner").GetString()), $"{name} has no owner");
            Assert.False(string.IsNullOrWhiteSpace(repo.GetProperty("RepoName").GetString()), $"{name} has no name");
        }

        Assert.True(root.TryGetProperty("ScanExclusions", out var exclusions) &&
                    exclusions.ValueKind == JsonValueKind.Array && exclusions.GetArrayLength() > 0);
    }
}
