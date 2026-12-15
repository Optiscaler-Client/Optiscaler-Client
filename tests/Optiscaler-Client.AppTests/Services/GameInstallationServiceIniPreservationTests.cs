using OptiscalerClient.Helpers;
using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Regression coverage for the "settings lost on update" bug: <see cref="GameInstallationService.InstallOptiScaler"/>
/// used to overwrite an existing <c>OptiScaler.ini</c> unconditionally when reinstalling over a prior
/// install, because the file is classified as "OptiScaler-created" and therefore skipped by the
/// normal backup-before-overwrite guard (correct for DLLs, wrong for a hand-edited config file).
///
/// These tests drive the real service against temp directories (<c>overrideGameDir</c> bypasses game
/// detection, and a fake <c>OptiScaler.dll</c>/template <c>OptiScaler.ini</c> stand in for a downloaded
/// cache) — no network access and no dependency on a real game install.
/// </summary>
[Trait("OS", "Shared")]
public sealed class GameInstallationServiceIniPreservationTests : IDisposable
{
    private readonly string _root;
    private readonly string _gameDir;
    private readonly string _cacheV1;
    private readonly string _cacheV2;
    private readonly Game _game;

    public GameInstallationServiceIniPreservationTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"IniPreserveTest_{Guid.NewGuid():N}");
        _gameDir = Path.Combine(_root, "Game");
        _cacheV1 = Path.Combine(_root, "cache_v1");
        _cacheV2 = Path.Combine(_root, "cache_v2");

        Directory.CreateDirectory(_gameDir);
        Directory.CreateDirectory(_cacheV1);
        Directory.CreateDirectory(_cacheV2);

        // v1 "downloaded" package: OptiScaler.dll marker + a stock template ini.
        File.WriteAllBytes(Path.Combine(_cacheV1, "OptiScaler.dll"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(_cacheV1, "OptiScaler.ini"),
            "[Render]\r\nUpscalerBackend=fsr\r\nWidth=1920\r\n\r\n[Inputs]\r\nDlss=auto\r\n");

        // v2 "downloaded" package: newer stock template that adds a brand-new key upstream.
        File.WriteAllBytes(Path.Combine(_cacheV2, "OptiScaler.dll"), [4, 5, 6]);
        File.WriteAllText(Path.Combine(_cacheV2, "OptiScaler.ini"),
            "[Render]\r\nUpscalerBackend=fsr\r\nWidth=1920\r\nNewKeyFromV2=defaultvalue\r\n\r\n[Inputs]\r\nDlss=auto\r\n");

        _game = new Game { Name = "TestGame", InstallPath = _gameDir, ExecutablePath = Path.Combine(_gameDir, "game.exe") };
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);

        // InstallOptiScaler also writes to the external backup store under %APPDATA%, keyed by
        // a slug of _gameDir's full path — clean that up too so test runs don't leave residue there.
        try
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var slug = GameDirectorySlugHelper.ComputeGameSlug(_gameDir);
            var backupRoot = Path.Combine(appData, "OptiscalerClient", "Backups", slug);
            if (Directory.Exists(backupRoot))
                Directory.Delete(backupRoot, recursive: true);
        }
        catch
        {
            // Best-effort cleanup only.
        }
    }

    private string ReadInstalledIni() => File.ReadAllText(Path.Combine(_gameDir, "OptiScaler.ini"));

    [Fact]
    public void InstallOptiScaler_UpdateWithNoProfile_PreservesHandEditedSettings_AndMergesNewTemplateKeys()
    {
        var installer = new GameInstallationService();

        // Fresh install of v1.0 — no profile selected (this is what the "quick update" button
        // and the built-in Default profile in ManageGameWindow's combo both resolve to).
        installer.InstallOptiScaler(_game, _cacheV1, "dxgi.dll", optiscalerVersion: "1.0", overrideGameDir: _gameDir);

        // Simulate a user hand-editing OptiScaler.ini directly, as is the normal OptiScaler workflow.
        var handEdited = ReadInstalledIni()
            .Replace("UpscalerBackend=fsr", "UpscalerBackend=xess")
            .Replace("Dlss=auto", "Dlss=true");
        File.WriteAllText(Path.Combine(_gameDir, "OptiScaler.ini"), handEdited);

        // Update to v1.1 via the same no-profile path.
        installer.InstallOptiScaler(_game, _cacheV2, "dxgi.dll", optiscalerVersion: "1.1", overrideGameDir: _gameDir);

        var finalIni = ReadInstalledIni();

        finalIni.Should().Contain("UpscalerBackend=xess", "the user's hand-edited value must survive the update");
        finalIni.Should().Contain("Dlss=true", "the user's hand-edited value must survive the update");
        finalIni.Should().Contain("NewKeyFromV2=defaultvalue", "new keys introduced by the updated template must still be picked up");
    }

    [Fact]
    public void InstallOptiScaler_FreshInstall_WritesTemplateIniAsIs()
    {
        var installer = new GameInstallationService();

        installer.InstallOptiScaler(_game, _cacheV1, "dxgi.dll", optiscalerVersion: "1.0", overrideGameDir: _gameDir);

        var ini = ReadInstalledIni();

        // No prior manifest exists yet, so the auto-preserve path must never engage —
        // the fresh template is written through unmodified.
        ini.Should().NotContain("Generated from profile", "a fresh install has nothing to auto-preserve");
        ini.Should().Contain("UpscalerBackend=fsr");
    }

    [Fact]
    public void InstallOptiScaler_UpdateWithExplicitProfile_UsesProfileSettings_NotHandEditedIni()
    {
        var installer = new GameInstallationService();

        installer.InstallOptiScaler(_game, _cacheV1, "dxgi.dll", optiscalerVersion: "1.0", overrideGameDir: _gameDir);

        // Hand-edit after install, same as the other scenario...
        var handEdited = ReadInstalledIni().Replace("UpscalerBackend=fsr", "UpscalerBackend=xess");
        File.WriteAllText(Path.Combine(_gameDir, "OptiScaler.ini"), handEdited);

        // ...but this time the caller explicitly supplies a profile with its own override.
        // That explicit choice must win over both the stock template and the hand-edited value.
        var explicitProfile = new OptiScalerProfile { Name = "Custom" };
        explicitProfile.IniSettings["Render"] = new Dictionary<string, string> { ["UpscalerBackend"] = "dlss" };

        installer.InstallOptiScaler(_game, _cacheV2, "dxgi.dll", optiscalerVersion: "1.1",
            overrideGameDir: _gameDir, profile: explicitProfile);

        var finalIni = ReadInstalledIni();

        finalIni.Should().Contain("UpscalerBackend=dlss", "an explicitly selected profile must take precedence over auto-preservation");
        finalIni.Should().NotContain("UpscalerBackend=xess");
    }
}
