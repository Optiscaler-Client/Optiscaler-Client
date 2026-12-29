// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Serialization;
using OptiscalerClient.Models;
using OptiscalerClient.Models.Help;

namespace OptiscalerClient.Helpers;

/// <summary>
/// One JSON options/type-info policy for the BCL-only paths that previously called
/// <see cref="JsonSerializer"/> without options. It mirrors OptimizerContext's options
/// (indented output, nulls omitted, default property names) so emitted keys stay identical, and
/// registers the exact types those call sites use so trimming never has to fall back to
/// reflection. Types owned by other workers keep their existing contexts.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(InstallationManifest))]
[JsonSerializable(typeof(Dictionary<string, ScanAnalysisCacheEntry>))]
[JsonSerializable(typeof(ScanAnalysisCacheEntry))]
[JsonSerializable(typeof(HelpPageConfig))]
[JsonSerializable(typeof(HelpPage))]
[JsonSerializable(typeof(HelpSection))]
[JsonSerializable(typeof(HelpContentItem))]
[JsonSerializable(typeof(Dictionary<string, string>))]
internal partial class AppJsonContext : JsonSerializerContext
{
}

/// <summary>Thin entry point so services never construct their own serializer options.</summary>
public static class AppJson
{
    public static JsonSerializerOptions Options => AppJsonContext.Default.Options;

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T? Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options);
}
