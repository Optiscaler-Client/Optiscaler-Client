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

using System.Text.Json;
using Xunit;

namespace OptiscalerClient.Tests;

/// <summary>
/// Recursively asserts that every value present in a legacy JSON document survived serialization
/// unchanged, ignoring keys the new schema materializes as defaults. Optional secret paths must be
/// absent from the serialized output instead.
/// </summary>
internal static class TestJsonAssertions
{
    public static void AssertLegacyValue(
        string path, JsonElement expected, JsonElement actual, Func<string, bool>? isSecretPath = null)
    {
        if (expected.ValueKind == JsonValueKind.Object)
        {
            Assert.Equal(JsonValueKind.Object, actual.ValueKind);
            foreach (var child in expected.EnumerateObject())
            {
                var childPath = $"{path}.{child.Name}";
                if (isSecretPath is not null && isSecretPath(childPath))
                {
                    Assert.False(actual.TryGetProperty(child.Name, out _),
                        $"secret key '{childPath}' must not be serialized");
                    continue;
                }
                Assert.True(actual.TryGetProperty(child.Name, out var childActual),
                    $"legacy key '{childPath}' was dropped");
                AssertLegacyValue(childPath, child.Value, childActual, isSecretPath);
            }
            return;
        }

        if (expected.ValueKind == JsonValueKind.Array)
        {
            Assert.Equal(JsonValueKind.Array, actual.ValueKind);
            var expectedItems = expected.EnumerateArray().ToList();
            var actualItems = actual.EnumerateArray().ToList();
            Assert.Equal(expectedItems.Count, actualItems.Count);
            for (var i = 0; i < expectedItems.Count; i++)
                AssertLegacyValue($"{path}[{i}]", expectedItems[i], actualItems[i], isSecretPath);
            return;
        }

        Assert.True(JsonElement.DeepEquals(expected, actual),
            $"legacy key '{path}' changed value: {expected.GetRawText()} -> {actual.GetRawText()}");
    }
}
