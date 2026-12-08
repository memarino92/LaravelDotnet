using System.Net;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

public class SingletonRouteTests
{
    // RouteSingletonTest exercises the same URLs, verbs and defaults for web and API singletons.
    [Theory]
    [InlineData(false, SingletonMode.Default, "show edit update")]
    [InlineData(false, SingletonMode.Creatable, "create store show edit update destroy")]
    [InlineData(false, SingletonMode.Destroyable, "show edit update destroy")]
    [InlineData(true, SingletonMode.Default, "show update")]
    [InlineData(true, SingletonMode.Creatable, "store show update destroy")]
    [InlineData(true, SingletonMode.Destroyable, "show update destroy")]
    public async Task RegistersAvailableActionsAtSingletonUrls(bool api, SingletonMode mode, string expected)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        var actions = new ResourceActions(Index: () => "index", Show: () => "show", Edit: () => "edit",
            Update: () => "update", Create: () => "create", Store: () => "store", Destroy: () => "destroy");
        if (api) app.MapLaravelApiSingleton("admin/avatar", actions, mode);
        else app.MapLaravelSingleton("admin/avatar", actions, mode);
        app.MapLaravelGet("/link", (HttpContext ctx, string name) => ctx.HasNamedRoute(name)
            ? Results.Text(ctx.RouteUrl(name, absolute: false)) : Results.NotFound());
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var enabled = expected.Split(' ');
        foreach (var (action, method, path) in new[]
        {
            ("create", HttpMethod.Get, "/admin/avatar/create"), ("show", HttpMethod.Get, "/admin/avatar"),
            ("edit", HttpMethod.Get, "/admin/avatar/edit"), ("store", HttpMethod.Post, "/admin/avatar"),
            ("update", HttpMethod.Put, "/admin/avatar"), ("update", HttpMethod.Patch, "/admin/avatar"),
            ("destroy", HttpMethod.Delete, "/admin/avatar")
        })
        {
            using var link = await client.GetAsync("/link?name=avatar." + action);
            using var request = new HttpRequestMessage(method, path);
            using var response = await client.SendAsync(request);
            if (enabled.Contains(action))
            {
                Assert.Equal(HttpStatusCode.OK, link.StatusCode);
                Assert.Equal(path, await link.Content.ReadAsStringAsync());
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                Assert.Equal(action, await response.Content.ReadAsStringAsync());
            }
            else
            {
                Assert.Equal(HttpStatusCode.NotFound, link.StatusCode);
                Assert.Equal(action is "edit" or "create" ? HttpStatusCode.NotFound : HttpStatusCode.MethodNotAllowed,
                    response.StatusCode);
            }
        }
        using var index = await client.GetAsync("/link?name=avatar.index");
        Assert.Equal(HttpStatusCode.NotFound, index.StatusCode);
    }
}
