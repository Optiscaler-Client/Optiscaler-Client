using OptiscalerClient.Models;

namespace OptiscalerClient.Services;

/// <summary>Order, UI labels and enable rule for one platform scanner.</summary>
public sealed record ScannerDescriptor(
    string Key,
    string LibraryLabel,
    string ErrorLabel,
    Func<ScanSourcesConfig, bool> IsEnabled);

/// <summary>A scanner instance together with its registry metadata.</summary>
public sealed record ScannerRegistration(ScannerDescriptor Descriptor, IGameScanner Scanner);

/// <summary>Source of the scanners a scan should run, in a stable order.</summary>
public interface IScannerProvider
{
    IReadOnlyList<ScannerRegistration> GetScanners();
}

/// <summary>
/// Holds the platform scanner definitions. Concrete scanner instances are supplied by
/// <see cref="PlatformServiceFactory"/> so this registry stays free of OS-specific
/// dependencies (and can be used from unit tests).
/// </summary>
public sealed class ScannerRegistry : IScannerProvider
{
    private static readonly ScannerDescriptor Steam = new("Steam", "Steam library", "Steam", c => c.ScanSteam);
    private static readonly ScannerDescriptor Heroic = new("Heroic", "Heroic library", "Heroic", c => c.ScanHeroic);
    private static readonly ScannerDescriptor Epic = new("Epic", "Epic Games library", "Epic", c => c.ScanEpic);
    private static readonly ScannerDescriptor Gog = new("GOG", "GOG library", "GOG", c => c.ScanGOG);
    private static readonly ScannerDescriptor Xbox = new("Xbox", "Xbox library (MS Store)", "Xbox", c => c.ScanXbox);
    private static readonly ScannerDescriptor Ea = new("EA", "EA App library", "EA", c => c.ScanEA);
    // Battle.net has no per-source toggle: it was always scanned on Windows.
    private static readonly ScannerDescriptor BattleNet = new("BattleNet", "Battle.net library", "Battle.net", _ => true);
    private static readonly ScannerDescriptor Ubisoft = new("Ubisoft", "Ubisoft Connect library", "Ubisoft", c => c.ScanUbisoft);
    private static readonly ScannerDescriptor Lutris = new("Lutris", "Lutris library", "Lutris", c => c.ScanLutris);
    private static readonly ScannerDescriptor Itch = new("Itch", "itch.io library", "itch.io", c => c.ScanItch);

    private static readonly IReadOnlyList<ScannerDescriptor> WindowsDescriptors =
        [Steam, Heroic, Epic, Gog, Xbox, Ea, BattleNet, Ubisoft, Itch];

    private static readonly IReadOnlyList<ScannerDescriptor> LinuxDescriptors =
        [Steam, Heroic, Lutris, Itch];

    private readonly IReadOnlyList<ScannerRegistration> _registrations;

    public ScannerRegistry(IReadOnlyList<ScannerDescriptor> descriptors, IReadOnlyList<IGameScanner> scanners)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        ArgumentNullException.ThrowIfNull(scanners);
        if (descriptors.Count != scanners.Count)
            throw new ArgumentException("Each scanner needs exactly one descriptor.", nameof(scanners));

        _registrations = descriptors
            .Zip(scanners, (descriptor, scanner) => new ScannerRegistration(descriptor, scanner))
            .ToArray();
    }

    public IReadOnlyList<ScannerRegistration> GetScanners() => _registrations;

    /// <summary>The canonical scanner order and rules for the given platform.</summary>
    public static IReadOnlyList<ScannerDescriptor> CreateDescriptors(bool isWindows) =>
        isWindows ? WindowsDescriptors : LinuxDescriptors;

    /// <summary>Wraps injected scanners with always-enabled rules (used by tests and DI).</summary>
    public static IReadOnlyList<ScannerRegistration> AllEnabled(IReadOnlyList<IGameScanner> scanners)
    {
        ArgumentNullException.ThrowIfNull(scanners);
        return scanners.Select((scanner, index) => new ScannerRegistration(
            new ScannerDescriptor($"Scanner{index}", $"Scanner {index} library", $"Scanner{index}", _ => true),
            scanner)).ToArray();
    }
}
