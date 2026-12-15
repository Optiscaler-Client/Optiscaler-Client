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
