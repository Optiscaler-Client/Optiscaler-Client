using OptiscalerClient.Models;
using Xunit;

namespace OptiscalerClient.Tests;

public class OptiScalerProfileTests
{
    [Fact]
    public void Clone_CopiesIniSettingsDeeply()
    {
        var profile = new OptiScalerProfile
        {
            Name = "Custom",
            Description = "Test profile",
            IsBuiltIn = true,
            CreatedBy = "Tester",
            IniSettings = new()
            {
                ["Plugins"] = new() { ["LoadAsiPlugins"] = "true" },
                ["Upscalers"] = new() { ["OutputUpscaler"] = "fsr3" }
            }
        };

        var clone = profile.Clone();

        Assert.Equal("Custom", clone.Name);
        Assert.Equal("Test profile", clone.Description);
        Assert.Equal("Tester", clone.CreatedBy);
        Assert.False(clone.IsBuiltIn);

        clone.IniSettings["Plugins"]["LoadAsiPlugins"] = "false";
        clone.IniSettings["Upscalers"]["OutputUpscaler"] = "dlss";

        Assert.Equal("true", profile.IniSettings["Plugins"]["LoadAsiPlugins"]);
        Assert.Equal("fsr3", profile.IniSettings["Upscalers"]["OutputUpscaler"]);
        Assert.NotSame(profile.IniSettings, clone.IniSettings);
        Assert.NotSame(profile.IniSettings["Plugins"], clone.IniSettings["Plugins"]);
    }

    [Fact]
    public void CreateDefault_IsBuiltInAndStartsWithoutCustomIni()
    {
        var profile = OptiScalerProfile.CreateDefault();

        Assert.Equal(OptiScalerProfile.BuiltInDefaultName, profile.Name);
        Assert.True(profile.IsBuiltIn);
        Assert.Equal("System", profile.CreatedBy);
        Assert.Empty(profile.IniSettings);
    }

    [Fact]
    public void CreateEmpty_IsUserProfileReadyForEditing()
    {
        var profile = OptiScalerProfile.CreateEmpty();

        Assert.Equal("New Profile", profile.Name);
        Assert.False(profile.IsBuiltIn);
        Assert.Equal("User", profile.CreatedBy);
        Assert.Empty(profile.IniSettings);
    }
}
