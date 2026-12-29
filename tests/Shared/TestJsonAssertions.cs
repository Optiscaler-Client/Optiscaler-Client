// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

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
