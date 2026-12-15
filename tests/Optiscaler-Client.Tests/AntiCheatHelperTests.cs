using OptiscalerClient.Helpers;
using Xunit;

namespace OptiscalerClient.Tests;

public class AntiCheatHelperTests : IDisposable
{
    private readonly TempDirectoryFixture _fixture = new("anticheat-tests");
    private string Root => _fixture.Root;

    public void Dispose() => _fixture.Dispose();

    [Theory]
    [InlineData("start_protected_game.exe")]
    [InlineData("EasyAntiCheat_EOS.exe")]
    [InlineData("EasyAntiCheat_x64.dll")]
    [InlineData("BEService.exe")]
    [InlineData("BEService_x64.exe")]
    [InlineData("BEClient_x64.dll")]
    [InlineData("AntiCheatInstaller.exe")]
    [InlineData("Elytra-Setup.msi")]
    [InlineData("EASYANTICHEAT_EOS.EXE")]
    public void IsAntiCheatFile_RecognizesKnownVendorsIgnoringCase(string fileName)
        => Assert.True(AntiCheatHelper.IsAntiCheatFile(fileName));

    [Theory]
    [InlineData("game.exe")]
    [InlineData("EasyAntiCheat_EOS.exe.bak")]
    [InlineData("")]
    public void IsAntiCheatFile_RejectsUnrelatedNames(string fileName)
        => Assert.False(AntiCheatHelper.IsAntiCheatFile(fileName));

    [Fact]
    public void DeclaredInSteamScript_DetectsAntiCheatInstallInstructions()
    {
        File.WriteAllText(Path.Combine(Root, "installscript.vdf"),
            "\"Install Denuvo Anti-Cheat\"\n{\n}");

        Assert.True(AntiCheatHelper.DeclaredInSteamScript(Root));
    }

    [Fact]
    public void DeclaredInSteamScript_IgnoresUnrelatedScriptsAndMissingFolder()
    {
        File.WriteAllText(Path.Combine(Root, "installscript.vdf"),
            "\"Install Steamworks Common Redistributables\"\n{\n}");

        Assert.False(AntiCheatHelper.DeclaredInSteamScript(Root));
        Assert.False(AntiCheatHelper.DeclaredInSteamScript(Path.Combine(Root, "missing")));
    }

    [Fact]
    public void DeclaredInSteamScript_DetectsHiddenScript()
    {
        // Dot-prefixed on Unix and Hidden-attributed on Windows: both are skipped by
        // EnumerationOptions' default AttributesToSkip, which used to bypass the gate.
        File.WriteAllText(Path.Combine(Root, ".hidden_installscript.vdf"),
            "\"Install Easy Anti-Cheat\"");

        Assert.True(AntiCheatHelper.DeclaredInSteamScript(Root));
        Assert.True(AntiCheatHelper.IsPresent(Root));
    }

    [Fact]
    public void DeclaredInSteamScript_DetectsNestedUpperCaseVdf()
    {
        var nested = Path.Combine(Root, "bin", "win64");
        Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(nested, "INSTALL_SCRIPT.VDF"),
            "\"Install BattlEye Anti-Cheat\"\n{\n}");

        Assert.True(AntiCheatHelper.DeclaredInSteamScript(Root));
        Assert.True(AntiCheatHelper.IsPresent(Root));
    }

    [Fact]
    public void IsPresent_FindsAntiCheatFilesInSubdirectories()
    {
        var nested = Path.Combine(Root, "EasyAntiCheat");
        Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(nested, "EasyAntiCheat_EOS.exe"), "");

        Assert.True(AntiCheatHelper.IsPresent(Root));
    }

    [Fact]
    public void IsPresent_ReturnsFalseForCleanOrInvalidGameFolders()
    {
        File.WriteAllText(Path.Combine(Root, "game.exe"), "");

        Assert.False(AntiCheatHelper.IsPresent(Root));
        Assert.False(AntiCheatHelper.IsPresent(null));
        Assert.False(AntiCheatHelper.IsPresent(string.Empty));
        Assert.False(AntiCheatHelper.IsPresent(Path.Combine(Root, "missing")));
    }
}
