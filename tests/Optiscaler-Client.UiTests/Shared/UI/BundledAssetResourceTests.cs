using Avalonia.Headless.XUnit;
using FluentAssertions;
using OptiscalerClient.Helpers;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests.Shared.UI;

[Trait("OS", "Shared")]
public class BundledAssetResourceTests
{
    [AvaloniaFact]
    public void AppLoadsBundledJsonConfigsFromEmbeddedResources_EvenFromEmptyWorkingDirectory()
    {
        var originalWorkingDirectory = Directory.GetCurrentDirectory();
        var emptyDirectory = Path.Combine(
            Path.GetTempPath(), "optiscaler-empty-cwd-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(emptyDirectory);
        try
        {
            Directory.SetCurrentDirectory(emptyDirectory);

            string[] jsonFiles =
            [
                "profile_editor_schema.json",
                "easy_profile_editor_schema.json",
                "dlss_version_map.json",
                "fsr_version_map.json",
                "xess_version_map.json",
                "help-pages.json",
                "dlssg_sm86_manifest.json",
            ];

            foreach (var fileName in jsonFiles)
            {
                AssetConfigLoader.Instance.TryRead(fileName, out var content)
                    .Should().BeTrue($"{fileName} should be loaded from the embedded app resources");
                content.Should().NotBeNullOrWhiteSpace();
            }

            new HelpPageService().LoadHelpPages().Should().NotBeEmpty();
            new DlssgSm86PackageService().Manifest.Should().NotBeNull();
        }
        finally
        {
            Directory.SetCurrentDirectory(originalWorkingDirectory);
            try { Directory.Delete(emptyDirectory, recursive: true); } catch { /* best effort */ }
        }
    }
}
