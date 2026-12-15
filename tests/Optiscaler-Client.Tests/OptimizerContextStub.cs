// Test-only stand-in for the app's source-generated JSON context. Linking the real context would
// drag in every cached model (including types that live in network-heavy services); only the two
// metadata tokens used by the services linked into this assembly are needed here. The reflection-
// based JsonTypeInfo is semantically identical for these plain DTOs.
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using OptiscalerClient.Models;

namespace OptiscalerClient.Models;

internal static class OptimizerContext
{
    internal static Context Default { get; } = new();

    internal sealed class Context
    {
        private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.General)
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver()
        };

        public JsonTypeInfo<InstallationManifest> InstallationManifest => Get<InstallationManifest>();
        public JsonTypeInfo<List<Game>> ListGame => Get<List<Game>>();

        private static JsonTypeInfo<T> Get<T>() => (JsonTypeInfo<T>)Options.GetTypeInfo(typeof(T));
    }
}
