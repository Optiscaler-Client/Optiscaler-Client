// Test-only stand-ins for the new phase-2 types. The linked-source test project deliberately does
// not reference the Avalonia app, so the two production types needed by the linked
// ExclusionService/AppConfiguration sources are mirrored here with the same public shape.
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using OptiscalerClient.Models;

namespace OptiscalerClient.Services
{
    public interface IConfigStore
    {
        string ConfigFilePath { get; }
        AppConfiguration Load();
        void Save(AppConfiguration config);
        IReadOnlyList<ScanExclusion> LoadExclusions();
    }

    public sealed class ConfigStore : IConfigStore
    {
        public ConfigStore(string configFilePath)
        {
            ConfigFilePath = configFilePath;
        }

        public string ConfigFilePath { get; }

        public AppConfiguration Load() => File.Exists(ConfigFilePath)
            ? JsonSerializer.Deserialize<AppConfiguration>(File.ReadAllText(ConfigFilePath)) ?? new()
            : new();

        public void Save(AppConfiguration config) =>
            File.WriteAllText(ConfigFilePath, JsonSerializer.Serialize(config));

        public IReadOnlyList<ScanExclusion> LoadExclusions()
        {
            try
            {
                if (!File.Exists(ConfigFilePath)) return ScanExclusionDefaults.CreateDefaultList();

                using var doc = JsonDocument.Parse(File.ReadAllText(ConfigFilePath));
                if (!doc.RootElement.TryGetProperty("ScanExclusions", out var arr) ||
                    arr.ValueKind != JsonValueKind.Array)
                    return ScanExclusionDefaults.CreateDefaultList();

                var list = new List<ScanExclusion>();
                foreach (var item in arr.EnumerateArray())
                {
                    list.Add(new ScanExclusion
                    {
                        Name = item.TryGetProperty("Name", out var n) ? n.GetString() ?? "" : "",
                        PathSegment = item.TryGetProperty("PathSegment", out var p) ? p.GetString() ?? "" : "",
                        PathRegex = item.TryGetProperty("PathRegex", out var r) ? r.GetString() ?? "" : ""
                    });
                }
                return list;
            }
            catch (Exception)
            {
                return ScanExclusionDefaults.CreateDefaultList();
            }
        }
    }
}
