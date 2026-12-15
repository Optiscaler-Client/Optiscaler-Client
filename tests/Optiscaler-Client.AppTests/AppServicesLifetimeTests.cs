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
