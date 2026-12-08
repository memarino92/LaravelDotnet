using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

public class DottedResourceTests
{
    // RoutingRouteTest::testResourceRouting and RouteSingletonTest::testNestedSingleton.
    [Fact]
    public async Task ComposesParentParametersAndDottedNamesAcrossResourceTypes()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.MapLaravelResource("admin/foo-bars.foo-baz", new(
            Show: (string foo_bar, string foo_baz) => foo_bar + ":" + foo_baz));
        app.MapLaravelSingleton("videos.thumbnail", new(Show: (string video) => "thumbnail " + video));
        app.MapLaravelApiResource("people.children.pets", new(
            Index: (string person, string child) => person + ":" + child));
        app.MapLaravelGet("/link", (HttpContext ctx) => ctx.RouteUrl("foo-bars.foo-baz.show",
            new { foo_bar = "A", foo_baz = "B" }, absolute: false));
        app.MapLaravelGet("/index-link", (HttpContext ctx) => ctx.RouteUrl("people.children.pets.index",
            new { person = 1, child = 2 }, absolute: false));
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var link = await client.GetStringAsync("/link");
        Assert.Equal("/admin/foo-bars/A/foo-baz/B", link);
        Assert.Equal("A:B", await client.GetStringAsync(link));
        Assert.Equal("thumbnail 123", await client.GetStringAsync("/videos/123/thumbnail"));
        var index = await client.GetStringAsync("/index-link");
        Assert.Equal("/people/1/children/2/pets", index);
        Assert.Equal("1:2", await client.GetStringAsync(index));
    }
}
