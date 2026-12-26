using System.Net;
using System.Net.Http;
using OptiscalerClient.Services;
using OptiscalerClient.Services.Components;
using OptiscalerClient.Tests;
using Xunit;

namespace OptiscalerClient.AppTests;

public sealed class AppUpdateServiceTests
{
    private static AppUpdateService CreateService(
        TempDirectoryFixture fixture, HttpStatusCode status, string body)
    {
        var store = new ConfigStore(Path.Combine(fixture.Root, "config.json"));
        var config = store.Load();
        config.Repositories.App.RepoOwner = "Optiscaler-Client";
        config.Repositories.App.RepoName = "Optiscaler-Client";
        var component = new ComponentManagementService(new ComponentServiceDependencies
        {
            ConfigStore = store,
        });
        var handler = new FakeHttpHandler(_ => TestHttp.Json(body, status));
        return new AppUpdateService(component, getHttpClient: () => new HttpClient(handler));
    }

    [Fact]
    public async Task CheckForAppUpdate_NewerTag_ReturnsTrueAndNormalizesVersion()
    {
        using var fixture = new TempDirectoryFixture("app-update");
        var service = CreateService(fixture, HttpStatusCode.OK, """{"tag_name":"v99.0.0","body":"notes"}""");

        Assert.True(await service.CheckForAppUpdateAsync());
        Assert.Equal("99.0.0", service.LatestVersion);
        Assert.Equal("notes", service.ReleaseNotes);
        Assert.False(service.IsError);
    }

    [Fact]
    public async Task CheckForAppUpdate_SameOrOlderTag_ReturnsFalse()
    {
        using var fixture = new TempDirectoryFixture("app-update");
        var service = CreateService(fixture, HttpStatusCode.OK, """{"tag_name":"v0.0.1"}""");

        Assert.False(await service.CheckForAppUpdateAsync());
        Assert.False(service.IsError);
    }

    [Fact]
    public async Task CheckForAppUpdate_ApiFailure_SetsErrorFlag()
    {
        using var fixture = new TempDirectoryFixture("app-update");
        var service = CreateService(fixture, HttpStatusCode.InternalServerError, "{}");

        Assert.False(await service.CheckForAppUpdateAsync());
        Assert.True(service.IsError);
    }
}
