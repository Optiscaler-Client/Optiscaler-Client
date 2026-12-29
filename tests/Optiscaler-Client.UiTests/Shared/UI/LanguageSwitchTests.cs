using Avalonia;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using Xunit;

namespace OptiscalerClient.Tests.Shared.UI;

[Trait("OS", "Shared")]
public class LanguageSwitchTests
{
    [AvaloniaFact]
    public void ChangeLanguage_ReplacesMergedStringsDictionary()
    {
        var app = Application.Current;
        app.Should().NotBeNull();

        try
        {
            App.ChangeLanguage("en").Should().BeTrue();
            app!.TryGetResource("TxtSettingsTitle", null, out var english).Should().BeTrue();
            english.Should().BeOfType<string>().Which.Should().Be("Settings");

            App.ChangeLanguage("tr").Should().BeTrue();
            App.CurrentLanguage.Should().Be("tr");
            app.TryGetResource("TxtSettingsTitle", null, out var turkish).Should().BeTrue();
            turkish.Should().BeOfType<string>().Which.Should().Be("Ayarlar");

            App.ChangeLanguage("en").Should().BeTrue();
            app.TryGetResource("TxtSettingsTitle", null, out var restored).Should().BeTrue();
            restored.Should().BeOfType<string>().Which.Should().Be("Settings");
        }
        finally
        {
            App.ChangeLanguage("en");
        }
    }
}
