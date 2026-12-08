using System.Net;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

public class ResourceRouteNameTests
{
    // RouteSingletonTest::testSingletonNames and RoutingRouteTest::testResourceRouteNaming.
    [Fact]
    public async Task OverridesActionNamesAndResourceNamesWhileKeepingOuterGroupNames()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        var names = new Dictionary<string, string> { ["show"] = "foo.show" };
        app.MapLaravelSingleton("avatar", new(Show: (HttpContext ctx) => ctx.CurrentRouteName(), Edit: () => "edit")
            { Names = names });
        names["show"] = "changed";
        var api = app.MapGroup("/api").WithNamePrefix("api.");
        api.MapLaravelResourceGroup("users", "user").MapLaravelResource("posts", "post",
            new(Show: () => "show", Index: () => "index") { ResourceName = "articles",
                Names = new Dictionary<string, string> { ["show"] = "read" } });
        app.MapLaravelGet("/link", (HttpContext ctx, string name) => ctx.HasNamedRoute(name)
            ? Results.Text(ctx.RouteUrl(name, absolute: false)) : Results.NotFound());
        app.MapLaravelGet("/index-link", (HttpContext ctx) =>
            ctx.RouteUrl("api.articles.index", new { user = 1 }, absolute: false));
        app.MapLaravelGet("/member-link", (HttpContext ctx) =>
            ctx.RouteUrl("api.read", new { user = 1, post = 2 }, absolute: false));
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        Assert.Equal("/avatar", await client.GetStringAsync("/link?name=foo.show"));
        Assert.Equal("foo.show", await client.GetStringAsync("/avatar"));
        Assert.Equal("/avatar/edit", await client.GetStringAsync("/link?name=avatar.edit"));
        Assert.Equal("/api/users/1/posts", await client.GetStringAsync("/index-link"));
        Assert.Equal("/api/users/1/posts/2", await client.GetStringAsync("/member-link"));
        using var previous = await client.GetAsync("/link?name=avatar.show");
        Assert.Equal(HttpStatusCode.NotFound, previous.StatusCode);
    }
}
