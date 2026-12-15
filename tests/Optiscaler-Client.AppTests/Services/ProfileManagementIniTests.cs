using FluentAssertions;
using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Unit.Services;

/// <summary>
/// Coverage for how <see cref="ProfileManagementService"/> turns a profile into OptiScaler.ini
/// (merged over the package's own template) and back (importing an ini as a profile).
/// </summary>
[Trait("OS", "Shared")]
public sealed class ProfileManagementIniTests : IDisposable
{
    private const string Template =
        "; OptiScaler template\r\n" +
        "[Render]\r\n" +
        "; which upscaler to use\r\n" +
        "UpscalerBackend=fsr\r\n" +
        "Width = 1920\r\n" +
        "\r\n" +
        "[Inputs]\r\n" +
        "Enabled=auto\r\n" +
        "\r\n" +
        "[FrameGen]\r\n" +
        "Enabled=false\r\n";

    private readonly string _dir;
    private readonly string _templatePath;
    private readonly ProfileManagementService _service = new();

    public ProfileManagementIniTests()
    {
        _dir = Path.Combine(Path.GetTempPath(), $"ProfileIniTest_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_dir);
        _templatePath = Path.Combine(_dir, "template.ini");
        File.WriteAllText(_templatePath, Template);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
            Directory.Delete(_dir, recursive: true);
    }

    private static OptiScalerProfile Profile(params (string Section, string Key, string Value)[] settings)
    {
        var profile = new OptiScalerProfile { Name = "Ini Test", Description = "desc" };
        foreach (var (section, key, value) in settings)
        {
            if (!profile.IniSettings.TryGetValue(section, out var keys))
                profile.IniSettings[section] = keys = new Dictionary<string, string>();
            keys[key] = value;
        }
        return profile;
    }

    private static List<string> Lines(string ini) => ini.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None).ToList();

    // ── GenerateOptiScalerIni ────────────────────────────────────────────────────

    [Fact]
    public void Generate_ReplacesTemplateValue_InPlace()
    {
        var lines = Lines(_service.GenerateOptiScalerIni(Profile(("Render", "UpscalerBackend", "dlss")), _templatePath));

        lines.Should().Contain("UpscalerBackend=dlss").And.NotContain("UpscalerBackend=fsr");
        lines.IndexOf("UpscalerBackend=dlss").Should().BeGreaterThan(lines.IndexOf("[Render]"))
            .And.BeLessThan(lines.IndexOf("[Inputs]"));
    }

    [Fact]
    public void Generate_KeyWithSpacesAroundEquals_IsStillReplaced()
    {
        var ini = _service.GenerateOptiScalerIni(Profile(("Render", "Width", "2560")), _templatePath);

        ini.Should().Contain("Width=2560").And.NotContain("Width = 1920");
    }

    [Fact]
    public void Generate_SameKeyInAnotherSection_IsLeftAlone()
    {
        var lines = Lines(_service.GenerateOptiScalerIni(Profile(("FrameGen", "Enabled", "true")), _templatePath));

        lines.Should().Contain("Enabled=auto", "[Inputs] Enabled is a different setting");
        lines.Should().Contain("Enabled=true");
    }

    [Fact]
    public void Generate_KeyMissingFromTemplate_IsInsertedIntoItsSection()
    {
        var lines = Lines(_service.GenerateOptiScalerIni(Profile(("Render", "NewKey", "1")), _templatePath));

        var index = lines.IndexOf("NewKey=1");
        index.Should().BeGreaterThan(lines.IndexOf("[Render]")).And.BeLessThan(lines.IndexOf("[Inputs]"),
            "OptiScaler only reads a key inside its own section");
    }

    [Fact]
    public void Generate_KeyForLastSection_IsAppendedAtTheEnd()
    {
        var lines = Lines(_service.GenerateOptiScalerIni(Profile(("FrameGen", "FGInput", "nofg")), _templatePath));

        lines.IndexOf("FGInput=nofg").Should().BeGreaterThan(lines.IndexOf("[FrameGen]"));
    }

    [Fact]
    public void Generate_SectionMissingFromTemplate_IsAddedAsANewSection()
    {
        var lines = Lines(_service.GenerateOptiScalerIni(Profile(("Spoofing", "Dxgi", "false")), _templatePath));

        lines.Should().Contain("[Spoofing]");
        lines.IndexOf("Dxgi=false").Should().Be(lines.IndexOf("[Spoofing]") + 1);
    }

    [Fact]
    public void Generate_KeepsCommentsAndUnconfiguredSettings()
    {
        var ini = _service.GenerateOptiScalerIni(Profile(("Render", "UpscalerBackend", "dlss")), _templatePath);

        ini.Should().Contain("; which upscaler to use");
        ini.Should().Contain("Enabled=auto");
        ini.Should().Contain("Enabled=false");
    }

    [Fact]
    public void Generate_HeaderNamesTheProfile()
    {
        _service.GenerateOptiScalerIni(Profile(), _templatePath)
            .Should().StartWith("; OptiScaler Configuration - Generated from profile: Ini Test");
    }

    [Fact]
    public void Generate_MissingTemplateFile_StillWritesEveryProfileSetting()
    {
        var ini = _service.GenerateOptiScalerIni(Profile(("Render", "UpscalerBackend", "dlss"), ("Custom", "Key", "v")),
            Path.Combine(_dir, "missing.ini"));

        ini.Should().Contain("UpscalerBackend=dlss");
        ini.Should().Contain("[Custom]").And.Contain("Key=v");
    }

    [Fact]
    public void WriteOptiScalerIniToFile_WritesNextToTheGame_UsingTheExistingIniAsTemplate()
    {
        var gameDir = Path.Combine(_dir, "Game");
        Directory.CreateDirectory(gameDir);
        File.WriteAllText(Path.Combine(gameDir, "OptiScaler.ini"), Template);

        _service.WriteOptiScalerIniToFile(gameDir, Profile(("Render", "UpscalerBackend", "xess")));

        var written = File.ReadAllText(Path.Combine(gameDir, "OptiScaler.ini"));
        written.Should().Contain("UpscalerBackend=xess").And.Contain("Width = 1920");
    }

    // ── CreateProfileFromIni ─────────────────────────────────────────────────────

    [Fact]
    public void CreateFromIni_ParsesSectionsAndTrimmedValues()
    {
        var profile = _service.CreateProfileFromIni(_templatePath, "Imported", "from test");

        profile.Name.Should().Be("Imported");
        profile.IsBuiltIn.Should().BeFalse();
        profile.IniSettings["Render"]["UpscalerBackend"].Should().Be("fsr");
        profile.IniSettings["Render"]["Width"].Should().Be("1920");
        profile.IniSettings["FrameGen"]["Enabled"].Should().Be("false");
    }

    [Fact]
    public void CreateFromIni_SkipsCommentsAndKeysOutsideAnySection()
    {
        var path = Path.Combine(_dir, "loose.ini");
        File.WriteAllText(path, "Orphan=1\r\n; Commented=2\r\n[A]\r\nKey=3\r\n");

        var profile = _service.CreateProfileFromIni(path, "Loose");

        profile.IniSettings.Should().ContainSingle().Which.Key.Should().Be("A");
        profile.IniSettings["A"].Should().ContainSingle().Which.Value.Should().Be("3");
    }

    [Fact]
    public void CreateFromIni_ValueContainingEquals_IsKeptWhole()
    {
        var path = Path.Combine(_dir, "equals.ini");
        File.WriteAllText(path, "[Paths]\r\nOptiDllPath=a=b\r\n");

        _service.CreateProfileFromIni(path, "Eq").IniSettings["Paths"]["OptiDllPath"].Should().Be("a=b");
    }

    [Fact]
    public void CreateFromIni_MissingFile_Throws()
    {
        var act = () => _service.CreateProfileFromIni(Path.Combine(_dir, "nope.ini"), "Nope");
        act.Should().Throw<FileNotFoundException>();
    }

    [Fact]
    public void RoundTrip_ProfileToIniToProfile_PreservesEverySetting()
    {
        var original = Profile(("Render", "UpscalerBackend", "dlss"), ("Render", "NewKey", "1"), ("Spoofing", "Dxgi", "false"));
        var path = Path.Combine(_dir, "roundtrip.ini");
        File.WriteAllText(path, _service.GenerateOptiScalerIni(original, _templatePath));

        var imported = _service.CreateProfileFromIni(path, "Round Trip");

        foreach (var (section, keys) in original.IniSettings)
            foreach (var (key, value) in keys)
                imported.IniSettings[section][key].Should().Be(value, $"[{section}] {key}");
    }

    // ── GetUniqueProfileName ─────────────────────────────────────────────────────

    [Fact]
    public void UniqueName_FreeName_IsReturnedAsIs()
    {
        var name = $"Unused {Guid.NewGuid():N}";
        _service.GetUniqueProfileName(name).Should().Be(name);
    }

    [Fact]
    public void UniqueName_TakenName_GetsANumberSuffix()
    {
        var name = $"Taken {Guid.NewGuid():N}";
        var profile = new OptiScalerProfile { Name = name };
        _service.SaveProfile(profile);
        try
        {
            _service.GetUniqueProfileName(name).Should().Be($"{name} (2)");
            _service.GetUniqueProfileName(name.ToUpperInvariant()).Should().Be($"{name.ToUpperInvariant()} (2)",
                "names are compared case-insensitively");
        }
        finally
        {
            _service.DeleteProfile(profile);
        }
    }
}
