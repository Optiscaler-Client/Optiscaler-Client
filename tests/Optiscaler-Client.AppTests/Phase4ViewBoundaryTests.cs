// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using System.Reflection;
using OptiscalerClient.Services;
using OptiscalerClient.Services.DlssNr;
using OptiscalerClient.Tests;
using OptiscalerClient.Views;
using OptiscalerClient.Views.Presentation;
using Xunit;

namespace OptiscalerClient.AppTests;

/// <summary>Minimal stand-in for a View host; no member is invoked by the constructors under test.</summary>
public class NoOpProxy : DispatchProxy
{
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => null;
}

/// <summary>
/// Phase 4 contracts: View branches read <see cref="IPlatformCapabilities"/>, and the View-owned
/// dialog/localization implementations satisfy the seams declared by the DLSS-NR services.
/// </summary>
public class Phase4ViewBoundaryTests
{
    private sealed class FakeCapabilities : IPlatformCapabilities
    {
        public bool SupportsXbox { get; init; }
        public bool SupportsLutris { get; init; }
        public bool SupportsDlssNrOnAmd { get; init; }
        public bool SupportsAmdNrBridge { get; init; }
        public bool SupportsDefenderExclusion { get; init; }
        public bool SupportsDesktopIntegration { get; init; }
    }


    [Fact]
    public void EachWindowsCapabilitySelectsTheWindowsViewBranches()
    {
        var windowsFakes = new IPlatformCapabilities[]
        {
            new FakeCapabilities { SupportsXbox = true },
            new FakeCapabilities { SupportsDefenderExclusion = true },
            new FakeCapabilities { SupportsAmdNrBridge = true },
        };

        foreach (var capabilities in windowsFakes)
        {
            Assert.True(capabilities.IsWindows());
            Assert.False(capabilities.IsLinux());
            Assert.Equal("daniel-only", capabilities.DlssNrMode());
            Assert.Equal("daniel-only", capabilities.DefaultDlssNrMode());
        }
    }

    [Fact]
    public void EachLinuxCapabilitySelectsTheLinuxViewBranches()
    {
        var linuxFakes = new IPlatformCapabilities[]
        {
            new FakeCapabilities { SupportsLutris = true },
            new FakeCapabilities { SupportsDesktopIntegration = true },
        };

        foreach (var capabilities in linuxFakes)
        {
            Assert.False(capabilities.IsWindows());
            Assert.True(capabilities.IsLinux());
            Assert.Equal(AmdNrBridgeService.BridgeMode, capabilities.DlssNrMode());
            Assert.Equal("daniel-and-opti", capabilities.DefaultDlssNrMode());
        }
    }

    [Fact]
    public void RealCapabilitiesDriveTheSameBranchAsTheHostOperatingSystem()
    {
        var capabilities = PlatformServiceFactory.CreatePlatformCapabilities();

        Assert.Equal(OperatingSystem.IsWindows(), capabilities.IsWindows());
        Assert.Equal(OperatingSystem.IsLinux(), capabilities.IsLinux());
        Assert.Equal(OperatingSystem.IsWindows() ? "daniel-only" : "daniel-and-opti",
            capabilities.DefaultDlssNrMode());
    }

    [PlatformFact(TestPlatform.Windows)]
    public void WindowsHostOffersTheBridgeModeOnly()
    {
        var capabilities = PlatformServiceFactory.CreatePlatformCapabilities();

        Assert.True(capabilities.SupportsAmdNrBridge);
        Assert.True(capabilities.IsWindows());
        Assert.Equal("daniel-only", AppViewServices.Platform.DefaultDlssNrMode());
    }

    [PlatformFact(TestPlatform.Linux)]
    public void LinuxHostSkipsTheWindowsBridgeBranch()
    {
        var capabilities = PlatformServiceFactory.CreatePlatformCapabilities();

        Assert.False(capabilities.SupportsAmdNrBridge);
        Assert.True(capabilities.IsLinux());
        Assert.Equal("daniel-and-opti", AppViewServices.Platform.DefaultDlssNrMode());
    }

    [Fact]
    public void PresentersAcceptAnInjectedCapabilityInstance()
    {
        IPlatformCapabilities capabilities = new FakeCapabilities { SupportsLutris = true };
        var host = DispatchProxy.Create<IManageGameHost, NoOpProxy>();
        var bulkHost = DispatchProxy.Create<IBulkInstallHost, NoOpProxy>();

        Assert.Same(capabilities, new ManageGamePresenter(host, capabilities).Platform);
        Assert.Same(capabilities, new BulkInstallOrchestrator(bulkHost, capabilities).Platform);
    }

    [Fact]
    public void ResourceLocalizerUsesAResourceWhenPresentAndFallsBackOtherwise()
    {
        ILocalizationService found = new ResourceLocalizationService(key => key == "Known" ? "localized" : null);
        ILocalizationService missing = new ResourceLocalizationService(_ => null);
        ILocalizationService throwing = new ResourceLocalizationService(_ => throw new InvalidOperationException());

        Assert.Equal("localized", found.GetString("Known", "fallback"));
        Assert.Equal("fallback", found.GetString("Other", "fallback"));
        Assert.Equal("fallback", missing.GetString("Missing", "fallback"));
        Assert.Equal("fallback", throwing.GetString("Broken", "fallback"));
    }

    [Fact]
    public async Task ViewDialogServiceImplementsTheDlssNrSeamsWithoutAnOwner()
    {
        IDialogService dialogs = new ViewDialogService(new ResourceLocalizationService(_ => null));

        Assert.False(await dialogs.ShowNvngxPickerAsync(null, null!, "", false));
        var answer = await dialogs.ShowDefenderExclusionOfferAsync(null, "title", "message", "confirm", "third");
        Assert.False(answer.Confirmed);
        Assert.Equal(DefenderExclusionChoice.Cancel, answer.Choice);
    }

    [Fact]
    public void AppViewServicesExposesStableDialogLocalizationAndPlatformInstances()
    {
        Assert.Same(AppViewServices.Dialogs, AppViewServices.Dialogs);
        Assert.Same(AppViewServices.Localization, AppViewServices.Localization);
        Assert.Same(PlatformServiceFactory.CreatePlatformCapabilities(), AppViewServices.Platform);
        Assert.IsAssignableFrom<IDialogService>(AppViewServices.Dialogs);
        Assert.IsAssignableFrom<ILocalizationService>(AppViewServices.Localization);
    }
}
