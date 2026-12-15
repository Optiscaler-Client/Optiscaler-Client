// Test-only stand-in for the cache-path lookup used by FrameGenerationConfigurationService's
// version probe. Keeping it here avoids linking the real ComponentManagementService (and with it
// Avalonia/Views) into the BCL-only test assembly. By default the probe is disabled by throwing:
// the production probe wraps the call in try/catch, so schema detection deterministically falls
// back to the version-number rules. Tests of the cached-INI branch opt in via CacheRootOverride.
namespace OptiscalerClient.Services;

internal sealed class ComponentManagementService
{
    internal static string? CacheRootOverride { get; set; }

    public string GetOptiScalerCachePath(string version)
        => CacheRootOverride is null
            ? throw new NotSupportedException("Cache probing is disabled in tests.")
            : Path.Combine(CacheRootOverride, "OptiScaler", version);
}
