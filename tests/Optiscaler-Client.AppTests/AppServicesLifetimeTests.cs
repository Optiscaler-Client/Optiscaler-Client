// Copyright (C) 2026 Agustín Montaña (Agustinm28)
// SPDX-License-Identifier: GPL-3.0-or-later

using OptiscalerClient.Services;
using Xunit;

namespace OptiscalerClient.AppTests;

/// <summary>The composition root must hand every caller the same lazily built service instance.</summary>
public sealed class AppServicesLifetimeTests
{
    [Fact]
    public void RepeatedAccess_ReturnsSameSingletonInstances()
    {
        Assert.Same(AppServices.Components, AppServices.Components);
        Assert.Same(AppServices.Installations, AppServices.Installations);
        Assert.Same(AppServices.FrameGeneration, AppServices.FrameGeneration);
        Assert.Same(AppServices.NetworkClientFactory, AppServices.NetworkClientFactory);
        Assert.Same(AppServices.NetworkService, AppServices.NetworkClientFactory);
    }
}
