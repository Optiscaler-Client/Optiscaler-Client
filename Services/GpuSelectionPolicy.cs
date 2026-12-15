namespace OptiscalerClient.Services;

/// <summary>
/// Shared GPU selection and description rules. Both detection services delegate here so
/// the UI sees the same primary/discrete choice and the same badge text on every OS.
/// </summary>
public static class GpuSelectionPolicy
{
    // Cards at or below 2 GB are treated as integrated; the cut-off is deliberately strict.
    private const ulong DiscreteVramThreshold = 2UL * 1024 * 1024 * 1024;
    private static readonly GpuVendor[] PreferredDiscreteVendors = [GpuVendor.NVIDIA, GpuVendor.AMD, GpuVendor.Intel];

    public static GpuInfo? SelectPrimary(IReadOnlyList<GpuInfo> gpus) =>
        gpus.Count > 0 ? gpus[0] : null;

    public static GpuInfo? SelectDiscrete(IReadOnlyList<GpuInfo> gpus)
    {
        if (gpus.Count == 0)
            return null;

        var discrete = gpus.Where(gpu => gpu.VideoMemoryBytes > DiscreteVramThreshold).ToArray();
        if (discrete.Length == 0)
            return gpus[0];

        foreach (var vendor in PreferredDiscreteVendors)
        {
            var match = Array.Find(discrete, gpu => gpu.Vendor == vendor);
            if (match != null)
                return match;
        }

        return discrete[0];
    }

    public static bool HasVendor(IReadOnlyList<GpuInfo> gpus, GpuVendor vendor) =>
        gpus.Any(gpu => gpu.Vendor == vendor);

    public static string Describe(IReadOnlyList<GpuInfo> gpus)
    {
        if (gpus.Count == 0)
            return "No GPU detected";

        if (gpus.Count == 1)
            return $"{VendorIcon(gpus[0].Vendor)} {gpus[0].Name}";

        var discrete = SelectDiscrete(gpus);
        if (discrete != null)
            return $"{VendorIcon(discrete.Vendor)} {discrete.Name} (+{gpus.Count - 1} more)";

        return $"{gpus.Count} GPUs detected";
    }

    public static string VendorIcon(GpuVendor vendor) => vendor switch
    {
        GpuVendor.NVIDIA => "🟢",
        GpuVendor.AMD => "🔴",
        GpuVendor.Intel => "🔵",
        _ => "⚪"
    };
}
