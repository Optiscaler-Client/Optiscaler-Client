using System.Net;
using System.Net.Http;
using System.Text;
using OptiscalerClient.Services;
using OptiscalerClient.Services.Components;
using Xunit;

namespace OptiscalerClient.AppTests;

public sealed class AppUpdateServiceTests
{
    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }

    private static AppUpdateService CreateService(HttpStatusCode status, string body)
    {
        var root = Path.Combine(Path.GetTempPath(), "AppUpdateTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var store = new ConfigStore(Path.Combine(root, "config.json"));
        var config = store.Load();
        config.Repositories.App.RepoOwner = "Optiscaler-Client";
        config.Repositories.App.RepoName = "Optiscaler-Client";
        var component = new ComponentManagementService(new ComponentServiceDependencies
        {
            ConfigStore = store,
        });
        var handler = new StubHandler(_ => new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        });
        return new AppUpdateService(component, getHttpClient: () => new HttpClient(handler));
    }

    [Fact]
    public async Task CheckForAppUpdate_NewerTag_ReturnsTrueAndNormalizesVersion()
    {
        var service = CreateService(HttpStatusCode.OK, """{"tag_name":"v99.0.0","body":"notes"}""");

        Assert.True(await service.CheckForAppUpdateAsync());
        Assert.Equal("99.0.0", service.LatestVersion);
        Assert.Equal("notes", service.ReleaseNotes);
        Assert.False(service.IsError);
    }

    [Fact]
    public async Task CheckForAppUpdate_SameOrOlderTag_ReturnsFalse()
    {
        var service = CreateService(HttpStatusCode.OK, """{"tag_name":"v0.0.1"}""");

        Assert.False(await service.CheckForAppUpdateAsync());
        Assert.False(service.IsError);
    }

    [Fact]
    public async Task CheckForAppUpdate_ApiFailure_SetsErrorFlag()
    {
        var service = CreateService(HttpStatusCode.InternalServerError, "{}");

        Assert.False(await service.CheckForAppUpdateAsync());
        Assert.True(service.IsError);
    }
}
