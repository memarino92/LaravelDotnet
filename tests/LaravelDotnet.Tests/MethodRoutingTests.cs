using System.Net;
using System.Net.Http.Json;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

public class MethodRoutingTests(MethodRoutingApp app) : IClassFixture<MethodRoutingApp>
{
    // RoutingRouteTest::testBasicDispatchingOfRoutes and testMatchesMethodAgainstRequests
    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    [InlineData("OPTIONS")]
    public async Task DispatchesTheHandlerForTheRegisteredVerb(string method)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), "/shared/27");
        using var response = await app.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(method + " 27", await response.Content.ReadAsStringAsync());
    }

    // RoutingRouteTest::testQueryRoutesAreDispatched, testQueryRoutesReceiveJsonBody
    [Fact]
    public async Task DispatchesQueryWithAJsonRequestBody()
    {
        using var request = new HttpRequestMessage(new HttpMethod("QUERY"), "/search")
        {
            Content = JsonContent.Create(new { filters = new { name = "taylor" } })
        };
        using var response = await app.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("taylor", await response.Content.ReadAsStringAsync());
        using var wrongMethod = await app.Client.GetAsync("/search");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, wrongMethod.StatusCode);
    }

    // RoutingRouteTest::testAnyRoutesRespondToQueryRequests and testHeadDispatcher
    [Theory]
    [InlineData("QUERY", "/any", HttpStatusCode.OK, "QUERY")]
    [InlineData("REPORT", "/any", HttpStatusCode.MethodNotAllowed, "")]
    [InlineData("HEAD", "/match", HttpStatusCode.OK, "")]
    [InlineData("POST", "/match", HttpStatusCode.OK, "POST")]
    [InlineData("PATCH", "/match", HttpStatusCode.MethodNotAllowed, "")]
    public async Task MatchesDeclaredMethodSets(string method, string path, HttpStatusCode status, string body)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        using var response = await app.Client.SendAsync(request);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(body, await response.Content.ReadAsStringAsync());
    }
}

public sealed class MethodRoutingApp : IAsyncLifetime
{
    public sealed record Filter(string Name);
    public sealed record Search(Filter Filters);
    private readonly WebApplication app;
    public HttpClient Client { get; } = new();

    public MethodRoutingApp()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        app = builder.Build();
        const string shared = "/shared/{id}";
        app.MapLaravelGet(shared, (int id) => $"GET {id}");
        app.MapLaravelPost(shared, (int id) => $"POST {id}");
        app.MapLaravelPut(shared, (int id) => $"PUT {id}");
        app.MapLaravelPatch(shared, (int id) => $"PATCH {id}");
        app.MapLaravelDelete(shared, (int id) => $"DELETE {id}");
        app.MapLaravelOptions(shared, (int id) => $"OPTIONS {id}");
        app.MapLaravelQuery("/search", (Search search) => search.Filters.Name);
        app.MapLaravelAny("/any", (HttpRequest request) => request.Method);
        app.MapLaravelMatch("/match", ["get", "POST"], (HttpRequest request) => request.Method);
    }

    public async Task InitializeAsync()
    {
        await app.StartAsync();
        Client.BaseAddress = new Uri(app.Urls.Single());
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        await app.DisposeAsync();
    }
}
