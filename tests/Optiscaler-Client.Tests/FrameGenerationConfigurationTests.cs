using OptiscalerClient.Models;
using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.Tests;

[Collection("CachedIniProbe")] // shares the static ComponentManagementService.CacheRootOverride
public class FrameGenerationConfigurationTests
{
    private readonly FrameGenerationConfigurationService _sut = new();

    private static FrameGenerationCapabilities Capabilities(params FrameGenerationRoute[] routes)
        => new() { AvailableRoutes = routes };

    [Fact]
    public void GetRecommendation_DisablesFrameGenerationOnAntiCheat()
    {
        var recommendation = _sut.GetRecommendation(new FrameGenerationCapabilities
        {
            IsAntiCheatDetected = true,
            IsDirectX12 = true,
            HasNativeDlssG = true
        });

        Assert.Equal(FrameGenerationRoute.Disabled, recommendation.Route);
        Assert.Equal(FrameGenerationRecommendationLevel.Unavailable, recommendation.Level);
    }

    [Fact]
    public void GetRecommendation_PrefersNativeDlssGViaStreamlineOnDx12()
    {
        var recommendation = _sut.GetRecommendation(new FrameGenerationCapabilities
        {
            HasNativeDlssG = true,
            IsDirectX12 = true
        });

        Assert.Equal(FrameGenerationRoute.DlssGStreamline, recommendation.Route);
        Assert.Equal(FrameGenerationOutput.FsrFg, recommendation.Output);
        Assert.Equal(FrameGenerationRecommendationLevel.Recommended, recommendation.Level);
    }

    [Fact]
    public void GetRecommendation_UsesXeFgOutputWhenRuntimeDependenciesExist()
    {
        var recommendation = _sut.GetRecommendation(new FrameGenerationCapabilities
        {
            HasNativeDlssG = true,
            IsDirectX12 = true,
            HasXeFgDependencies = true
        });

        Assert.Equal(FrameGenerationOutput.XeFg, recommendation.Output);
    }

    [Fact]
    public void GetRecommendation_FallsBackToNukemForLegacyDlssG()
    {
        var recommendation = _sut.GetRecommendation(new FrameGenerationCapabilities
        {
            HasNativeDlssG = true
        });

        Assert.Equal(FrameGenerationRoute.Nukem, recommendation.Route);
        Assert.Equal(FrameGenerationOutput.Nukem, recommendation.Output);
        Assert.Equal(MultiFrameGenerationMode.X2, recommendation.MultiFrameMode);
        Assert.Equal(FrameGenerationRecommendationLevel.Recommended, recommendation.Level);
    }

    [Fact]
    public void GetRecommendation_UsesNativeFsr3WhenAvailable()
    {
        var recommendation = _sut.GetRecommendation(new FrameGenerationCapabilities
        {
            HasNativeFsr3 = true
        });

        Assert.Equal(FrameGenerationRoute.Fsr31Native, recommendation.Route);
        Assert.Equal(FrameGenerationOutput.FsrFg, recommendation.Output);
        Assert.Equal(FrameGenerationRecommendationLevel.Recommended, recommendation.Level);
    }

    [Fact]
    public void GetRecommendation_TreatsOptiFgAsExperimentalLastResort()
    {
        var recommendation = _sut.GetRecommendation(new FrameGenerationCapabilities
        {
            IsDirectX12 = true
        });

        Assert.Equal(FrameGenerationRoute.OptiFg, recommendation.Route);
        Assert.Equal(FrameGenerationRecommendationLevel.Experimental, recommendation.Level);
    }

    [Fact]
    public void GetRecommendation_DisablesWhenNoSafeRouteExists()
    {
        var recommendation = _sut.GetRecommendation(Capabilities());

        Assert.Equal(FrameGenerationRoute.Disabled, recommendation.Route);
        Assert.Equal(FrameGenerationRecommendationLevel.Unavailable, recommendation.Level);
    }

    [Fact]
    public void GetAvailableMfgModes_UsesExpectedModesPerProvider()
    {
        var capabilities = Capabilities();

        Assert.Equal(
            new[] { MultiFrameGenerationMode.Auto },
            _sut.GetAvailableMfgModes(FrameGenerationRoute.Disabled, FrameGenerationOutput.Auto, capabilities));

        Assert.Equal(
            new[]
            {
                MultiFrameGenerationMode.Auto, MultiFrameGenerationMode.X2, MultiFrameGenerationMode.X3,
                MultiFrameGenerationMode.X4, MultiFrameGenerationMode.X5, MultiFrameGenerationMode.X6
            },
            _sut.GetAvailableMfgModes(FrameGenerationRoute.Fsr31Native, FrameGenerationOutput.XeFg, capabilities));

        Assert.Equal(
            new[] { MultiFrameGenerationMode.X2 },
            _sut.GetAvailableMfgModes(FrameGenerationRoute.Fsr31Native, FrameGenerationOutput.FsrFg, capabilities));
    }

    [Fact]
    public void GetAvailableMfgModes_OffersDlssEnablerMultipliersOnSupportedGpu()
    {
        var capabilities = new FrameGenerationCapabilities { SupportsDynamicMfg = true };

        var modes = _sut.GetAvailableMfgModes(
            FrameGenerationRoute.DlssGStreamline, FrameGenerationOutput.DlssG, capabilities,
            FrameGenerationNvngxReplacement.Arturs);

        Assert.Contains(MultiFrameGenerationMode.X6, modes);
        Assert.Contains(MultiFrameGenerationMode.Dynamic, modes);

        var withoutDynamic = _sut.GetAvailableMfgModes(
            FrameGenerationRoute.DlssGStreamline, FrameGenerationOutput.DlssG, Capabilities(),
            FrameGenerationNvngxReplacement.Arturs);

        Assert.DoesNotContain(MultiFrameGenerationMode.Dynamic, withoutDynamic);
    }

    [Fact]
    public void ResolveEffectiveRoute_NukemOutputForcesNukemRoute()
    {
        var settings = new GameFrameGenerationSettings
        {
            Route = FrameGenerationRoute.DlssGStreamline,
            Output = FrameGenerationOutput.Nukem
        };

        Assert.Equal(FrameGenerationRoute.Nukem, _sut.ResolveEffectiveRoute(settings, new FrameGenerationRecommendation(), Capabilities()));
    }

    [Fact]
    public void ResolveEffectiveRoute_KeepsExplicitRoute()
    {
        var settings = new GameFrameGenerationSettings { Route = FrameGenerationRoute.OptiFg };

        Assert.Equal(FrameGenerationRoute.OptiFg, _sut.ResolveEffectiveRoute(settings, new FrameGenerationRecommendation(), Capabilities()));
    }

    [Fact]
    public void ResolveEffectiveRoute_ArtursDlssGOutputSelectsStreamlineWithoutNativeAssets()
    {
        var settings = new GameFrameGenerationSettings
        {
            Route = FrameGenerationRoute.Auto,
            Output = FrameGenerationOutput.DlssG,
            NvngxReplacement = FrameGenerationNvngxReplacement.Arturs
        };

        Assert.Equal(FrameGenerationRoute.DlssGStreamline, _sut.ResolveEffectiveRoute(settings, new FrameGenerationRecommendation(), Capabilities()));
    }

    [Fact]
    public void ResolveEffectiveRoute_PrefersNukemOverStreamlineWhenAvailable()
    {
        var recommendation = new FrameGenerationRecommendation { Route = FrameGenerationRoute.DlssGStreamline };

        var autoSettings = new GameFrameGenerationSettings { Route = FrameGenerationRoute.Auto };

        Assert.Equal(FrameGenerationRoute.Nukem, _sut.ResolveEffectiveRoute(
            autoSettings, recommendation, Capabilities(FrameGenerationRoute.Nukem)));
        Assert.Equal(FrameGenerationRoute.DlssGStreamline, _sut.ResolveEffectiveRoute(
            autoSettings, recommendation, Capabilities()));
    }

    [Fact]
    public void RequiresStreamline_OnlyForStreamlineRouteOrDlssGOutput()
    {
        Assert.False(_sut.RequiresStreamline(
            new GameFrameGenerationSettings { Route = FrameGenerationRoute.Disabled, Output = FrameGenerationOutput.DlssG }, Capabilities()));
        Assert.True(_sut.RequiresStreamline(
            new GameFrameGenerationSettings { Route = FrameGenerationRoute.DlssGStreamline }, Capabilities()));
        Assert.True(_sut.RequiresStreamline(
            new GameFrameGenerationSettings { Route = FrameGenerationRoute.Fsr31Native, Output = FrameGenerationOutput.DlssG }, Capabilities()));
        Assert.False(_sut.RequiresStreamline(
            new GameFrameGenerationSettings { Route = FrameGenerationRoute.Nukem, Output = FrameGenerationOutput.FsrFg }, Capabilities()));
    }

    [Fact]
    public void BuildIniSettings_DisablesFrameGenerationWithoutWritingProviderKeys()
    {
        var result = _sut.BuildIniSettings(
            new GameFrameGenerationSettings { Route = FrameGenerationRoute.Disabled },
            Capabilities(FrameGenerationRoute.Disabled));

        Assert.Equal("false", result["FrameGen"]["Enabled"]);
        Assert.False(result["FrameGen"].ContainsKey("FGInput"));
        Assert.False(result["FrameGen"].ContainsKey("FGOutput"));
    }

    [Fact]
    public void BuildIniSettings_RejectsUnavailableRouteAndAntiCheat()
    {
        Assert.Throws<InvalidOperationException>(() => _sut.BuildIniSettings(
            new GameFrameGenerationSettings { Route = FrameGenerationRoute.OptiFg }, Capabilities()));

        Assert.Throws<InvalidOperationException>(() => _sut.BuildIniSettings(
            new GameFrameGenerationSettings { Route = FrameGenerationRoute.Fsr31Native },
            new FrameGenerationCapabilities
            {
                IsAntiCheatDetected = true,
                AvailableRoutes = new[] { FrameGenerationRoute.Fsr31Native }
            }));
    }

    [Fact]
    public void BuildIniSettings_DisabledIgnoresLegacyMultiplierAndAntiCheat()
    {
        var capabilities = new FrameGenerationCapabilities
        {
            IsAntiCheatDetected = true,
            AvailableRoutes = new[] { FrameGenerationRoute.Disabled }
        };

        var result = _sut.BuildIniSettings(
            new GameFrameGenerationSettings
            {
                Route = FrameGenerationRoute.Disabled,
                // Older saved settings used X2 as their default; it must not block install/uninstall.
                MultiFrameMode = MultiFrameGenerationMode.X2
            },
            capabilities);

        Assert.Equal("false", result["FrameGen"]["Enabled"]);
    }

    [Fact]
    public void BuildIniSettings_MapsNativeFsr3RouteAndXeFgMultiplier()
    {
        var result = _sut.BuildIniSettings(
            new GameFrameGenerationSettings
            {
                Route = FrameGenerationRoute.Fsr31Native,
                Output = FrameGenerationOutput.XeFg,
                MultiFrameMode = MultiFrameGenerationMode.X5
            },
            Capabilities(FrameGenerationRoute.Fsr31Native));

        Assert.Equal("true", result["FrameGen"]["Enabled"]);
        Assert.Equal("fsrfg", result["FrameGen"]["FGInput"]);
        Assert.Equal("xefg", result["FrameGen"]["FGOutput"]);
        Assert.Equal("4", result["XeFG"]["InterpolationCount"]);
    }

    [Fact]
    public void BuildIniSettings_UsesNightlySchemaForNukemWhenVersionSupportsIt()
    {
        var settings = new GameFrameGenerationSettings
        {
            Route = FrameGenerationRoute.Nukem,
            Output = FrameGenerationOutput.Nukem
        };
        var capabilities = Capabilities(FrameGenerationRoute.Nukem);

        var stable = _sut.BuildIniSettings(settings, capabilities, "0.9.5");
        Assert.Equal("nukems", stable["FrameGen"]["FGInput"]);
        Assert.Equal("nukems", stable["FrameGen"]["FGOutput"]);
        Assert.False(stable["FrameGen"].ContainsKey("FGNvngxReplacement"));

        var nightly = _sut.BuildIniSettings(settings, capabilities, "nightly-20260910");
        Assert.Equal("nvngxfg", nightly["FrameGen"]["FGInput"]);
        Assert.Equal("nvngxfg", nightly["FrameGen"]["FGOutput"]);
        Assert.Equal("Nukems", nightly["FrameGen"]["FGNvngxReplacement"]);

        // The 0.10 numbering must reach the same schema through the version rules, not just via the tag.
        var numericNightly = _sut.BuildIniSettings(settings, capabilities, "0.10.0");
        Assert.Equal("nvngxfg", numericNightly["FrameGen"]["FGInput"]);
        Assert.Equal("Nukems", numericNightly["FrameGen"]["FGNvngxReplacement"]);
    }

    [Fact]
    public void BuildIniSettings_AutoOutputUsesRecommendationOutput()
    {
        var settings = new GameFrameGenerationSettings
        {
            Route = FrameGenerationRoute.Fsr31Native,
            Output = FrameGenerationOutput.Auto
        };

        var fsrFg = _sut.BuildIniSettings(settings, new FrameGenerationCapabilities
        {
            HasNativeFsr3 = true,
            AvailableRoutes = new[] { FrameGenerationRoute.Fsr31Native }
        });
        Assert.Equal("fsrfg", fsrFg["FrameGen"]["FGOutput"]);
        Assert.False(fsrFg.ContainsKey("XeFG"));

        var xeFg = _sut.BuildIniSettings(settings, new FrameGenerationCapabilities
        {
            HasNativeFsr3 = true,
            HasXeFgDependencies = true,
            AvailableRoutes = new[] { FrameGenerationRoute.Fsr31Native }
        });
        Assert.Equal("xefg", xeFg["FrameGen"]["FGOutput"]);
        Assert.True(xeFg.ContainsKey("XeFG"));
    }

    [Fact]
    public void BuildIniSettings_WritesDlssEnablerReplacementAndInterpolationCount()
    {
        var result = _sut.BuildIniSettings(
            new GameFrameGenerationSettings
            {
                Route = FrameGenerationRoute.Auto,
                Output = FrameGenerationOutput.DlssG,
                NvngxReplacement = FrameGenerationNvngxReplacement.Arturs,
                MultiFrameMode = MultiFrameGenerationMode.X3
            },
            Capabilities());

        Assert.Equal("dlssg", result["FrameGen"]["FGOutput"]);
        Assert.Equal("Arturs", result["FrameGen"]["FGNvngxReplacement"]);
        Assert.Equal("2", result["DLSSG"]["InterpolationCount"]);
    }

    [Fact]
    public void BuildIniSettings_AddsHudFixForOptiFg()
    {
        var result = _sut.BuildIniSettings(
            new GameFrameGenerationSettings
            {
                Route = FrameGenerationRoute.OptiFg,
                Output = FrameGenerationOutput.FsrFg
            },
            Capabilities(FrameGenerationRoute.OptiFg));

        Assert.Equal("true", result["HUDFix"]["HUDFix"]);
    }

    [Fact]
    public void BuildIniSettings_WritesDynamicMfgKeysOnlyForNightlySchema()
    {
        var capabilities = new FrameGenerationCapabilities { SupportsDynamicMfg = true };
        var settings = new GameFrameGenerationSettings
        {
            Route = FrameGenerationRoute.Auto,
            Output = FrameGenerationOutput.DlssG,
            NvngxReplacement = FrameGenerationNvngxReplacement.Arturs,
            MultiFrameMode = MultiFrameGenerationMode.Dynamic,
            DynamicTargetFps = 60
        };

        var nightly = _sut.BuildIniSettings(settings, capabilities, "nightly-20260910");
        Assert.Equal("true", nightly["DLSSG"]["ForceDMFG"]);
        Assert.Equal("60", nightly["DLSSG"]["FramerateTargetDMFG"]);
        Assert.False(nightly["DLSSG"].ContainsKey("InterpolationCount"));

        settings.DynamicTargetFps = null;
        var withoutTarget = _sut.BuildIniSettings(settings, capabilities, "nightly-20260910");
        Assert.Equal("auto", withoutTarget["DLSSG"]["FramerateTargetDMFG"]);

        var stable = _sut.BuildIniSettings(settings, capabilities, "0.9.5");
        Assert.False(stable["DLSSG"].ContainsKey("ForceDMFG"));
        Assert.Equal("auto", stable["DLSSG"]["InterpolationCount"]);
    }

    [Theory]
    [InlineData(FrameGenerationRoute.DlssGStreamline, FrameGenerationOutput.FsrFg, "dlssg", "fsrfg")]
    [InlineData(FrameGenerationRoute.Fsr30Native, FrameGenerationOutput.FsrFg, "fsrfg30", "fsrfg")]
    [InlineData(FrameGenerationRoute.OptiFg, FrameGenerationOutput.FsrFg, "upscaler", "fsrfg")]
    [InlineData(FrameGenerationRoute.Fsr31Native, FrameGenerationOutput.DlssGWithNvngx, "fsrfg", "dlssgwithnvngx")]
    [InlineData(FrameGenerationRoute.Fsr31Native, FrameGenerationOutput.Auto, "fsrfg", "nofg")]
    public void BuildIniSettings_MapsRoutesAndOutputsToIniValues(
        FrameGenerationRoute route, FrameGenerationOutput output, string expectedInput, string expectedOutput)
    {
        var result = _sut.BuildIniSettings(
            new GameFrameGenerationSettings { Route = route, Output = output }, Capabilities(route));

        Assert.Equal(expectedInput, result["FrameGen"]["FGInput"]);
        Assert.Equal(expectedOutput, result["FrameGen"]["FGOutput"]);
    }

    [Theory]
    [InlineData(FrameGenerationNvngxReplacement.Nukems, "Nukems")]
    [InlineData(FrameGenerationNvngxReplacement.Ffx, "FFX")]
    [InlineData(FrameGenerationNvngxReplacement.Arturs, "Arturs")]
    [InlineData(FrameGenerationNvngxReplacement.Combo, "Combo")]
    public void BuildIniSettings_MapsEveryNvngxReplacementValue(
        FrameGenerationNvngxReplacement replacement, string expected)
    {
        var result = _sut.BuildIniSettings(
            new GameFrameGenerationSettings
            {
                Route = FrameGenerationRoute.Auto,
                Output = FrameGenerationOutput.DlssG,
                NvngxReplacement = replacement
            },
            new FrameGenerationCapabilities
            {
                HasNativeDlssG = true,
                IsDirectX12 = true,
                AvailableRoutes = new[] { FrameGenerationRoute.DlssGStreamline }
            });

        Assert.Equal(expected, result["FrameGen"]["FGNvngxReplacement"]);
    }

    [Fact]
    public void BuildIniSettings_AdvancedModeBypassesRouteAvailabilityGate()
    {
        var result = _sut.BuildIniSettings(
            new GameFrameGenerationSettings
            {
                Route = FrameGenerationRoute.OptiFg,
                AdvancedMode = true
            },
            Capabilities());

        Assert.Equal("true", result["FrameGen"]["Enabled"]);
    }

    [Fact]
    public void BuildIniSettings_RejectsUnsupportedMultiFrameMode()
    {
        Assert.Throws<InvalidOperationException>(() => _sut.BuildIniSettings(
            new GameFrameGenerationSettings
            {
                Route = FrameGenerationRoute.Fsr31Native,
                Output = FrameGenerationOutput.FsrFg,
                MultiFrameMode = MultiFrameGenerationMode.X6
            },
            Capabilities(FrameGenerationRoute.Fsr31Native)));
    }

    [Fact]
    public void BuildIniSettings_NightlyReplacementKeyAppliesForRouteAlone()
    {
        var result = _sut.BuildIniSettings(
            new GameFrameGenerationSettings { Route = FrameGenerationRoute.Nukem },
            Capabilities(FrameGenerationRoute.Nukem),
            "nightly-20260910");

        Assert.Equal("Nukems", result["FrameGen"]["FGNvngxReplacement"]);
    }

    [Fact]
    public void ResolveEffectiveRoute_ExplicitNonNukemOutputKeepsRecommendedRoute()
    {
        var recommendation = new FrameGenerationRecommendation { Route = FrameGenerationRoute.DlssGStreamline };

        Assert.Equal(FrameGenerationRoute.DlssGStreamline, _sut.ResolveEffectiveRoute(
            new GameFrameGenerationSettings
            {
                Route = FrameGenerationRoute.Auto,
                Output = FrameGenerationOutput.XeFg
            },
            recommendation,
            Capabilities(FrameGenerationRoute.Nukem)));
    }

    [Fact]
    public void RequiresStreamline_CoversAutoResolutionPaths()
    {
        Assert.True(_sut.RequiresStreamline(
            new GameFrameGenerationSettings
            {
                Route = FrameGenerationRoute.Auto,
                Output = FrameGenerationOutput.DlssG,
                NvngxReplacement = FrameGenerationNvngxReplacement.Arturs
            },
            Capabilities()));

        Assert.False(_sut.RequiresStreamline(
            new GameFrameGenerationSettings { Route = FrameGenerationRoute.Auto },
            new FrameGenerationCapabilities
            {
                HasNativeDlssG = true,
                IsDirectX12 = true,
                AvailableRoutes = new[] { FrameGenerationRoute.Nukem }
            }));
    }

    [Fact]
    public void GetAvailableMfgModes_CoversAutoOutputAndComboProvider()
    {
        Assert.Equal(
            new[] { MultiFrameGenerationMode.X2 },
            _sut.GetAvailableMfgModes(FrameGenerationRoute.DlssGStreamline, FrameGenerationOutput.Auto, Capabilities()));

        Assert.Equal(
            new[]
            {
                MultiFrameGenerationMode.Auto, MultiFrameGenerationMode.X2, MultiFrameGenerationMode.X3,
                MultiFrameGenerationMode.X4, MultiFrameGenerationMode.X5, MultiFrameGenerationMode.X6
            },
            _sut.GetAvailableMfgModes(
                FrameGenerationRoute.DlssGStreamline, FrameGenerationOutput.DlssG, Capabilities(),
                FrameGenerationNvngxReplacement.Combo));
    }

    [Theory]
    [InlineData(FrameGenerationNvngxReplacement.None)]
    [InlineData(FrameGenerationNvngxReplacement.Nukems)]
    [InlineData(FrameGenerationNvngxReplacement.Ffx)]
    public void GetAvailableMfgModes_LimitsDlssGToX2WithoutDlssEnablerProvider(
        FrameGenerationNvngxReplacement replacement)
        => Assert.Equal(
            new[] { MultiFrameGenerationMode.X2 },
            _sut.GetAvailableMfgModes(
                FrameGenerationRoute.DlssGStreamline, FrameGenerationOutput.DlssG, Capabilities(), replacement));

    [Fact]
    public void UsesNightlyFrameGenerationSchema_CachedIniOverridesVersionGuess()
    {
        var root = Path.Combine(Path.GetTempPath(), "optiscaler-schema-test-" + Guid.NewGuid().ToString("N"));
        var iniDir = Path.Combine(root, "OptiScaler", "0.9.6");
        Directory.CreateDirectory(iniDir);
        var iniPath = Path.Combine(iniDir, "OptiScaler.ini");

        try
        {
            ComponentManagementService.CacheRootOverride = root;

            // A cached 0.9.6 that ships the key is authoritative, despite the version number.
            File.WriteAllText(iniPath, "[FrameGen]\nFGNvngxReplacement=Nukems\n");
            Assert.True(FrameGenerationConfigurationService.UsesNightlyFrameGenerationSchema("0.9.6"));

            // A cached 0.10 without the key disproves the version-based guess.
            var newerDir = Path.Combine(root, "OptiScaler", "0.10.0");
            Directory.CreateDirectory(newerDir);
            File.WriteAllText(Path.Combine(newerDir, "OptiScaler.ini"), "[FrameGen]\nEnabled=true\n");
            Assert.False(FrameGenerationConfigurationService.UsesNightlyFrameGenerationSchema("0.10.0"));
        }
        finally
        {
            ComponentManagementService.CacheRootOverride = null;
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("0.9.4", false)]
    [InlineData("v0.9.5", false)]
    [InlineData("0.9.10-pre", false)]
    [InlineData("nightly-20260910", true)]
    [InlineData("NIGHTLY-20260910", true)]
    [InlineData("0.9.6", false)]
    [InlineData("0.10.0", true)]
    [InlineData("v0.10.0", true)]
    public void UsesNightlyFrameGenerationSchema_RecognizesNightlyVocabulary(string? version, bool expected)
        => Assert.Equal(expected, FrameGenerationConfigurationService.UsesNightlyFrameGenerationSchema(version));
}
