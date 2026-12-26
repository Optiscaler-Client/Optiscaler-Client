using OptiscalerClient.Helpers;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.RegularExpressions;

namespace OptiscalerClient.Services;

[SupportedOSPlatform("linux")]
public class LinuxGpuDetectionService : IGpuDetectionService
{
    private readonly object _gpuCacheLock = new();
    private GpuInfo[]? _cachedGpus;
    private bool _hasCachedGpus;
    private DateTime _cacheTimestampUtc;
    // Detection is cached to keep the UI responsive, but not forever: hot-plugging a GPU or
    // updating the driver must eventually show up without restarting the app.
    private static readonly TimeSpan _cacheLifetime = TimeSpan.FromMinutes(5);
    private Dictionary<string, NvidiaSmiEntry>? _nvidiaSmiEntries;

    private sealed class NvidiaSmiEntry
    {
        public string? Name;
        public ulong MemoryBytes;
        public string? DriverVersion;
    }

    // Virtual so tests can supply a fixed GPU list to the selection helpers below.
    public virtual GpuInfo[] DetectGPUs() => DetectGPUs(forceRefresh: false);

    private GpuInfo[] DetectGPUs(bool forceRefresh)
    {
        lock (_gpuCacheLock)
        {
            if (!forceRefresh && _hasCachedGpus && _cachedGpus is not null &&
                !GpuSelectionHelper.ShouldRefreshCache(_cacheTimestampUtc, DateTime.UtcNow, _cacheLifetime))
                return _cachedGpus;

            _nvidiaSmiEntries = null;

            var result = DetectGPUsCore();
            _cachedGpus = result;
            _hasCachedGpus = true;
            _cacheTimestampUtc = DateTime.UtcNow;
            return result;
        }
    }

    protected virtual GpuInfo[] DetectGPUsCore()
    {
        try
        {
            var gpus = new List<GpuInfo>();
            const string drmPath = "/sys/class/drm";

            if (!Directory.Exists(drmPath))
                return Array.Empty<GpuInfo>();

            foreach (var cardDir in Directory.GetDirectories(drmPath, "card*"))
            {
                // Only process top-level card entries (card0, card1, ...) not sub-connectors
                if (!Regex.IsMatch(Path.GetFileName(cardDir), @"^card\d+$"))
                    continue;

                var devicePath = Path.Combine(cardDir, "device");
                if (!Directory.Exists(devicePath)) continue;

                var vendorFile = Path.Combine(devicePath, "vendor");
                if (!File.Exists(vendorFile)) continue;

                var vendorId = File.ReadAllText(vendorFile).Trim().ToLowerInvariant();
                var vendor = vendorId switch
                {
                    "0x10de" => GpuVendor.NVIDIA,
                    "0x1002" => GpuVendor.AMD,
                    "0x8086" => GpuVendor.Intel,
                    _ => GpuVendor.Unknown
                };

                if (vendor == GpuVendor.Unknown) continue;

                var gpu = new GpuInfo
                {
                    Vendor = vendor,
                    Name = GetGpuName(devicePath, vendor),
                    VideoMemoryBytes = GetVram(devicePath, vendor),
                    DriverVersion = GetDriverVersion(devicePath, vendor)
                };

                gpus.Add(gpu);
            }

            return gpus.ToArray();
        }
        catch
        {
            return Array.Empty<GpuInfo>();
        }
    }

    private string GetGpuName(string devicePath, GpuVendor vendor)
    {
        try
        {
            var vendorIdRaw = File.ReadAllText(Path.Combine(devicePath, "vendor")).Trim();
            var deviceIdRaw = File.Exists(Path.Combine(devicePath, "device"))
                ? File.ReadAllText(Path.Combine(devicePath, "device")).Trim()
                : "";

            var shortVendor = vendorIdRaw.Replace("0x", "").PadLeft(4, '0').ToLowerInvariant();
            var shortDevice = deviceIdRaw.Replace("0x", "").PadLeft(4, '0').ToLowerInvariant();

            // 0. Vendor-specific databases/tools give the exact retail model, which the generic PCI
            //    tables cannot (they share one entry across a whole chip family, e.g.
            //    "Radeon RX 9070/9070 XT/9070 GRE" for every Navi 48 board).
            var exactName = vendor switch
            {
                GpuVendor.AMD => LookupAmdgpuIds(shortDevice, GetPciRevision(devicePath)),
                GpuVendor.NVIDIA => QueryNvidiaSmiName(devicePath),
                _ => null
            };
            if (!string.IsNullOrWhiteSpace(exactName))
                return exactName;

            // 1. Try lspci (fastest, most accurate)
            var lspciOutput = RunProcess("lspci", $"-d {shortVendor}:{shortDevice} -mm", timeoutMs: 2000);
            if (!string.IsNullOrWhiteSpace(lspciOutput))
            {
                var parts = Regex.Matches(lspciOutput, "\"([^\"]*)\"");
                if (parts.Count >= 3)
                    return BuildCleanGpuName(vendor, parts[2].Groups[1].Value);
            }

            // 2. Fallback: parse pci.ids directly (works without lspci installed)
            var (idsVendorName, idsDeviceName) = LookupPciIds(shortVendor, shortDevice);
            if (!string.IsNullOrEmpty(idsDeviceName))
                return BuildCleanGpuName(vendor, idsDeviceName);
            if (!string.IsNullOrEmpty(idsVendorName))
                return idsVendorName;
        }
        catch { }

        return vendor switch
        {
            GpuVendor.NVIDIA => "NVIDIA GPU",
            GpuVendor.AMD => "AMD GPU",
            GpuVendor.Intel => "Intel GPU",
            _ => "Unknown GPU"
        };
    }

    /// <summary>
    /// pci.ids / lspci -mm device fields carry the chip codename plus the marketing name in a
    /// trailing bracket, e.g. "Navi 48 [Radeon RX 9070/9070 XT/9070 GRE]". Keep only that bracketed
    /// marketing name and prefix a short vendor label, instead of the raw codename + full legal
    /// vendor string (e.g. "Advanced Micro Devices, Inc. [AMD/ATI] Navi 48 [Radeon RX ...]"), which
    /// is what fastfetch/neofetch-style tools show and what fits in a UI badge.
    /// </summary>
    internal static string BuildCleanGpuName(GpuVendor vendor, string deviceField)
    {
        var marketingName = ExtractBracketedMarketingName(deviceField);
        var vendorLabel = vendor switch
        {
            GpuVendor.NVIDIA => "NVIDIA",
            GpuVendor.AMD => "AMD",
            GpuVendor.Intel => "Intel",
            _ => ""
        };

        return string.IsNullOrEmpty(vendorLabel) ? marketingName : $"{vendorLabel} {marketingName}".Trim();
    }

    internal static string ExtractBracketedMarketingName(string deviceField)
    {
        var match = Regex.Match(deviceField, @"\[([^\[\]]+)\]\s*$");
        return match.Success ? match.Groups[1].Value.Trim() : deviceField.Trim();
    }

    private static readonly string[] _amdgpuIdsPaths =
    [
        "/usr/share/libdrm/amdgpu.ids",
        "/usr/local/share/libdrm/amdgpu.ids",
        // Flatpak: the runtime itself has no libdrm data, the Mesa GL extension ships it instead
        "/usr/lib/x86_64-linux-gnu/GL/default/share/libdrm/amdgpu.ids",
        "/usr/lib/aarch64-linux-gnu/GL/default/share/libdrm/amdgpu.ids",
    ];

    /// <summary>
    /// "nvidia-smi" from PATH, or inside Flatpak (where the host's copy isn't visible) the one shipped
    /// by the NVIDIA GL extension matching the host driver (GL/nvidia-&lt;version&gt;/bin), if any.
    /// </summary>
    private static string ResolveNvidiaSmi()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("FLATPAK_ID")))
            return "nvidia-smi";

        try
        {
            foreach (var glDir in new[] { "/usr/lib/x86_64-linux-gnu/GL", "/usr/lib/aarch64-linux-gnu/GL" })
            {
                if (!Directory.Exists(glDir)) continue;
                var smi = Directory.GetDirectories(glDir, "nvidia-*")
                    .Select(d => Path.Combine(d, "bin", "nvidia-smi"))
                    .FirstOrDefault(File.Exists);
                if (smi != null) return smi;
            }
        }
        catch { }

        return "nvidia-smi";
    }

    private static readonly Lazy<string> _nvidiaSmi = new(ResolveNvidiaSmi);

    /// <summary>
    /// Reads the PCI revision of the device as an uppercase hex string without the "0x" prefix
    /// (sysfs exposes e.g. "0xc0" -> "C0"), which is the form amdgpu.ids uses.
    /// </summary>
    internal static string? GetPciRevision(string devicePath)
    {
        try
        {
            var revFile = Path.Combine(devicePath, "revision");
            if (!File.Exists(revFile)) return null;

            var rev = File.ReadAllText(revFile).Trim();
            if (rev.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                rev = rev.Substring(2);

            return string.IsNullOrEmpty(rev) ? null : rev.PadLeft(2, '0').ToUpperInvariant();
        }
        catch { return null; }
    }

    /// <summary>
    /// Looks up the exact AMD marketing name in libdrm's amdgpu.ids database, which keys on
    /// device id + PCI revision and therefore distinguishes boards sharing a device id
    /// (7550/C0 = "AMD Radeon RX 9070 XT", 7550/C3 = "AMD Radeon RX 9070", ...).
    /// This is the same source tools like LACT use.
    /// Format: "device_id,\trevision_id,\tproduct_name".
    /// </summary>
    private static string? LookupAmdgpuIds(string deviceId, string? revisionId)
    {
        var idsFile = _amdgpuIdsPaths.FirstOrDefault(File.Exists);
        return idsFile == null ? null : LookupAmdgpuIds(deviceId, revisionId, idsFile);
    }

    internal static string? LookupAmdgpuIds(string deviceId, string? revisionId, string idsFile)
    {
        if (string.IsNullOrEmpty(revisionId)) return null;

        try
        {
            foreach (var line in File.ReadLines(idsFile))
            {
                if (line.Length == 0 || line.StartsWith('#')) continue;

                var parts = line.Split(',');
                if (parts.Length < 3) continue;

                if (!parts[0].Trim().Equals(deviceId, StringComparison.OrdinalIgnoreCase)) continue;
                if (!parts[1].Trim().Equals(revisionId, StringComparison.OrdinalIgnoreCase)) continue;

                var name = string.Join(',', parts.Skip(2)).Trim();
                if (!string.IsNullOrEmpty(name))
                    return name;
            }
        }
        catch { }

        return null;
    }

    /// <summary>
    /// Asks the proprietary driver for the exact model name, matching by PCI bus id so multi-GPU
    /// systems map each sysfs card to its own entry.
    /// </summary>
    private string? QueryNvidiaSmiName(string devicePath)
    {
        EnsureNvidiaSmiEntries();
        return FindNvidiaSmiEntry(GetPciBusId(devicePath))?.Name;
    }

    private void EnsureNvidiaSmiEntries()
    {
        if (_nvidiaSmiEntries is not null) return;

        var entries = new Dictionary<string, NvidiaSmiEntry>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var output = RunProcess(_nvidiaSmi.Value, "--query-gpu=pci.bus_id,name,memory.total,driver_version --format=csv,noheader,nounits", timeoutMs: 3000, readAllLines: true);
            if (!string.IsNullOrWhiteSpace(output))
            {
                foreach (var rawLine in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line)) continue;

                    var parts = line.Split(',', 4);
                    if (parts.Length < 4) continue;

                    var busId = parts[0].Trim();
                    if (string.IsNullOrEmpty(busId)) continue;

                    var name = parts[1].Trim();
                    var memoryText = parts[2].Trim();
                    var driver = parts[3].Trim();

                    ulong memoryBytes = 0;
                    if (ulong.TryParse(memoryText, out var memoryMiB))
                        memoryBytes = memoryMiB * 1024UL * 1024UL;

                    entries[busId] = new NvidiaSmiEntry
                    {
                        Name = string.IsNullOrEmpty(name) ? null : name,
                        MemoryBytes = memoryBytes,
                        DriverVersion = string.IsNullOrEmpty(driver) ? null : driver
                    };
                }
            }
        }
        catch { }

        _nvidiaSmiEntries = entries;
    }

    private NvidiaSmiEntry? FindNvidiaSmiEntry(string? busId)
    {
        EnsureNvidiaSmiEntries();
        if (_nvidiaSmiEntries is null || _nvidiaSmiEntries.Count == 0)
            return null;

        if (busId is not null)
        {
            foreach (var kv in _nvidiaSmiEntries)
            {
                if (kv.Key.EndsWith(busId, StringComparison.OrdinalIgnoreCase))
                    return kv.Value;
            }
        }

        if (_nvidiaSmiEntries.Count == 1)
            return _nvidiaSmiEntries.Values.First();

        return null;
    }

    /// <summary>Picks the name for <paramref name="busId"/> out of nvidia-smi's
    /// "pci.bus_id,name" CSV output.</summary>
    internal static string? MatchNvidiaSmiName(string? output, string? busId)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(output)) return null;

            string? firstName = null;
            foreach (var line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var sep = line.IndexOf(',');
                if (sep < 0) continue;

                var lineBus = line.Substring(0, sep).Trim();
                var name = line.Substring(sep + 1).Trim();
                if (string.IsNullOrEmpty(name)) continue;

                firstName ??= name;

                // nvidia-smi pads the domain ("00000000:03:00.0" vs sysfs "0000:03:00.0")
                if (busId != null && lineBus.EndsWith(busId, StringComparison.OrdinalIgnoreCase))
                    return name;
            }

            // Single-GPU systems: no bus id match needed
            return busId == null ? firstName : null;
        }
        catch { return null; }
    }

    internal static string? GetPciBusId(string devicePath)
    {
        try
        {
            var resolved = Directory.ResolveLinkTarget(devicePath, returnFinalTarget: true)?.FullName ?? devicePath;
            var busId = Path.GetFileName(resolved.TrimEnd(Path.DirectorySeparatorChar));
            return Regex.IsMatch(busId, @"^[0-9a-fA-F]{4}:[0-9a-fA-F]{2}:[0-9a-fA-F]{2}\.\d$") ? busId : null;
        }
        catch { return null; }
    }

    private static readonly string[] _pciIdsPaths =
    [
        "/usr/share/hwdata/pci.ids",
        "/usr/share/misc/pci.ids",
        "/usr/share/pci.ids",
    ];

    /// <summary>
    /// Looks up vendor + device names from a local pci.ids database file.
    /// Format:
    ///   vendorid  Vendor Name
    ///   \tdeviceid  Device Name
    /// </summary>
    private static (string? VendorName, string? DeviceName) LookupPciIds(string vendorId, string deviceId)
    {
        var idsFile = _pciIdsPaths.FirstOrDefault(File.Exists);
        return idsFile == null ? (null, null) : LookupPciIds(vendorId, deviceId, idsFile);
    }

    internal static (string? VendorName, string? DeviceName) LookupPciIds(string vendorId, string deviceId, string idsFile)
    {
        try
        {
            string? vendorName = null;
            string? deviceName = null;
            bool inVendor = false;

            foreach (var line in File.ReadLines(idsFile))
            {
                if (line.StartsWith('#') || string.IsNullOrWhiteSpace(line))
                    continue;

                if (!line.StartsWith('\t'))
                {
                    // vendor line: "10de  NVIDIA Corporation"
                    inVendor = line.StartsWith(vendorId, StringComparison.OrdinalIgnoreCase);
                    if (inVendor)
                        vendorName = line.Substring(4).Trim();
                    else if (vendorName != null)
                        break; // past our vendor section
                }
                else if (inVendor && line.StartsWith('\t') && !line.StartsWith("\t\t"))
                {
                    // device line: "\t687f  Vega 10 XL/XT [Radeon RX Vega 56/64]"
                    var stripped = line.TrimStart('\t');
                    if (stripped.StartsWith(deviceId, StringComparison.OrdinalIgnoreCase))
                    {
                        deviceName = stripped.Substring(4).Trim();
                        break;
                    }
                }
            }

            return (vendorName, deviceName);
        }
        catch { }

        return (null, null);
    }

    private ulong GetVram(string devicePath, GpuVendor vendor)
    {
        // AMD exposes VRAM size directly via sysfs
        if (vendor == GpuVendor.AMD)
        {
            var vramFile = Path.Combine(devicePath, "mem_info_vram_total");
            if (File.Exists(vramFile) && ulong.TryParse(File.ReadAllText(vramFile).Trim(), out var vram))
                return vram;
        }

        // NVIDIA: VRAM comes from the batched nvidia-smi query (one process per DetectGPUs call).
        // Never fall back to a separate per-GPU query — it returns the first GPU's memory for every card.
        if (vendor == GpuVendor.NVIDIA)
        {
            var info = FindNvidiaSmiEntry(GetPciBusId(devicePath));
            if (info is not null && info.MemoryBytes > 0)
                return info.MemoryBytes;
        }

        return 0;
    }

    private string GetDriverVersion(string devicePath, GpuVendor vendor)
    {
        if (vendor == GpuVendor.NVIDIA)
        {
            var info = FindNvidiaSmiEntry(GetPciBusId(devicePath));
            if (!string.IsNullOrWhiteSpace(info?.DriverVersion))
                return info.DriverVersion!;
        }

        var modulePath = vendor switch
        {
            GpuVendor.AMD => "/sys/module/amdgpu/version",
            GpuVendor.Intel => "/sys/module/i915/version",
            _ => null
        };

        if (modulePath != null && File.Exists(modulePath))
            return File.ReadAllText(modulePath).Trim();

        return "Unknown";
    }

    /// <summary>
    /// Task-based process helper used by the synchronous contract below and available to async
    /// callers/tests. Reads both pipes concurrently while the process runs, enforces the same
    /// timeout/kill/drain bounds as the old blocking implementation, and reports failures as null.
    /// </summary>
    internal static async Task<string?> RunProcessAsync(
        string fileName,
        string args,
        int timeoutMs,
        bool readAllLines = false,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var psi = new ProcessStartInfo(fileName, args)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = Process.Start(psi);
            if (proc == null) return null;

            // Start draining both streams before waiting to avoid the classic pipe-buffer deadlock
            // when the child writes more than the OS pipe buffer.
            var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = proc.StandardError.ReadToEndAsync(cancellationToken);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(Math.Max(0, timeoutMs));
            try
            {
                await proc.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                // Bounded wait: a grandchild holding the pipes must not hang GPU detection forever.
                try
                {
                    await proc.WaitForExitAsync(CancellationToken.None)
                        .WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None)
                        .ConfigureAwait(false);
                }
                catch { }
                try
                {
                    await Task.WhenAll(
                        stdoutTask.WaitAsync(TimeSpan.FromSeconds(2), CancellationToken.None),
                        stderrTask.WaitAsync(TimeSpan.FromSeconds(2), CancellationToken.None)).ConfigureAwait(false);
                }
                catch { }
                return null;
            }

            // Bounded stream drain too: WaitForExit can return while a child still holds stdout.
            var output = await DrainWithTimeoutAsync(stdoutTask, TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            if (output is null)
                return null;

            // stderr content is intentionally unused, but observe it so a late failure is not unobserved.
            try { await stderrTask.WaitAsync(TimeSpan.FromSeconds(2), CancellationToken.None).ConfigureAwait(false); }
            catch { }

            return readAllLines
                ? output
                : output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    private static async Task<string?> DrainWithTimeoutAsync(Task<string> readTask, TimeSpan timeout)
    {
        try
        {
            return await readTask.WaitAsync(timeout).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    private string? RunProcess(string fileName, string args, int timeoutMs, bool readAllLines = false)
        => RunProcessAsync(fileName, args, timeoutMs, readAllLines).GetAwaiter().GetResult();

    /// <summary>
    /// Runs detection off the caller's thread. The synchronous <see cref="IGpuDetectionService"/>
    /// contract stays intact; UI code that has an async context can await this instead.
    /// </summary>
    public virtual Task<GpuInfo[]> DetectGPUsAsync(CancellationToken cancellationToken = default) =>
        Task.Run(DetectGPUs, cancellationToken);

    public GpuInfo? GetPrimaryGPU() => GpuSelectionPolicy.SelectPrimary(DetectGPUs());

    public GpuInfo? GetDiscreteGPU() => GpuSelectionPolicy.SelectDiscrete(DetectGPUs());

    public bool HasGPU(GpuVendor vendor) => GpuSelectionPolicy.HasVendor(DetectGPUs(), vendor);

    public string GetGPUDescription() => GpuSelectionPolicy.Describe(DetectGPUs());
}
