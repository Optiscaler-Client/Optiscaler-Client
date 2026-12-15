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

using System.Collections.Generic;
using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class Eglv2ManifestHelperTests
{
    [Fact]
    public void ParseInstallations_LastRecordWinsAndMalformedLinesAreSkipped()
    {
        var jsonl = string.Join("\n",
            """{"header":"ignored"}""",
            """{"installationId":"a","dir":"/games/a","itemId":"item-a","artifactId":"app-a","complete":false}""",
            """{"installationId":"a","dir":"/games/a","itemId":"item-a","artifactId":"app-a","complete":true}""",
            """{"installationId":"b","dir":"/games/b","complete":true}""",
            """{"installationId":"c","dir":"/games/c","artifactId":"app-c","complete":true}""",
            "{ broken json");

        var parsed = Eglv2ManifestHelper.ParseInstallations(jsonl);

        Assert.Equal(3, parsed.Count);
        Assert.True(parsed["a"].Complete);
        Assert.Equal("/games/a", parsed["A"].Directory); // ids are compared case-insensitively
        Assert.Equal("item-a", parsed["a"].ItemId);
        Assert.Equal("app-a", parsed["a"].AppName);
        Assert.Null(parsed["b"].ItemId);
        Assert.Null(parsed["b"].AppName);
        Assert.Equal("item-a", Eglv2ManifestHelper.PickAppId(parsed["a"])); // itemId wins over artifactId
        Assert.Equal("app-c", Eglv2ManifestHelper.PickAppId(parsed["c"]));   // artifactId is the middle fallback
        Assert.Equal("Unknown", Eglv2ManifestHelper.PickAppId(parsed["b"]));
    }

    [Fact]
    public void ParseInstallations_SkipsRecordsWithoutIdOrDirectory()
    {
        var jsonl = string.Join("\n",
            """{"dir":"/games/no-id","complete":true}""",
            """{"installationId":"no-dir","complete":true}""",
            """{"installationId":"ok","dir":"/games/ok","complete":true}""");

        var parsed = Eglv2ManifestHelper.ParseInstallations(jsonl);

        Assert.Single(parsed);
        Assert.Equal("/games/ok", parsed["ok"].Directory);
    }

    [Fact]
    public void ParseLibraryCache_KeepsFirstTitlePerItemIdIgnoringCase()
    {
        var json = """
            {"items":[
              {"appId":{"itemId":"item-a"},"title":"First Title"},
              {"appId":{"itemId":"ITEM-A"},"title":"Duplicate Title"},
              {"title":"No Item Id"}
            ]}
            """;

        var titles = Eglv2ManifestHelper.ParseLibraryCache(json);

        Assert.Single(titles);
        Assert.Equal("First Title", titles["item-a"]);
    }

    [Fact]
    public void ParseCatalogCache_MapsItemIdsToTitles()
    {
        var json = """
            {"items":{
              "item-a":{"item":{"title":"Catalog Title"}},
              "item-b":{"item":{}}
            }}
            """;

        var titles = Eglv2ManifestHelper.ParseCatalogCache(json);

        Assert.Single(titles);
        Assert.Equal("Catalog Title", titles["ITEM-A"]);
    }

    [Fact]
    public void PickTitle_UsesCachedTitleThenFallsBackToInstallFolder()
    {
        var titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Item-A"] = "My Game",
            ["Blank"] = "   "
        };

        Assert.Equal("My Game", Eglv2ManifestHelper.PickTitle(titles, "item-a", "/games/fallback-one"));
        Assert.Equal("fallback-two", Eglv2ManifestHelper.PickTitle(titles, "missing", "/games/fallback-two/"));
        Assert.Equal("fallback-three", Eglv2ManifestHelper.PickTitle(titles, "blank", "/games/fallback-three"));
    }
}
