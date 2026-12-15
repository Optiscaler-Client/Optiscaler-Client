using OptiscalerClient.Services;

namespace OptiscalerClient.Tests.Common;

/// <summary>
/// A fully controllable in-memory implementation of <see cref="IGpuDetectionService"/>.
/// Inject it anywhere the production code asks for an <see cref="IGpuDetectionService"/>.
/// </summary>
public sealed class FakeGpuDetectionService : IGpuDetectionService
{
    private readonly GpuInfo[] _gpus;

    /// <param name="gpus">
    /// The GPUs to expose. Pass zero items to simulate "no GPU detected".
    /// </param>
    public FakeGpuDetectionService(params GpuInfo[] gpus)
    {
        _gpus = gpus;
    }

    public GpuInfo[] DetectGPUs() => _gpus;

    public GpuInfo? GetPrimaryGPU() => _gpus.FirstOrDefault();

    public GpuInfo? GetDiscreteGPU()
        => _gpus.FirstOrDefault(g => g.Vendor != GpuVendor.Intel)
           ?? _gpus.FirstOrDefault();

    public bool HasGPU(GpuVendor vendor) => _gpus.Any(g => g.Vendor == vendor);

    public string GetGPUDescription()
        => _gpus.Length == 0
               ? "No GPU"
               : string.Join(", ", _gpus.Select(g => g.Name));
}
