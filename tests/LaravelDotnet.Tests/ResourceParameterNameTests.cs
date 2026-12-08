using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

public class ResourceParameterNameTests
{
    // RoutingRouteTest::testResourceRouting and ResourceRegistrar::getResourceWildcard.
    [Fact]
    public async Task DerivesMemberParametersFromTheResourcePath()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.MapLaravelResource("admin/foo-bars", new(Show: (string foo_bar) => foo_bar));
        app.MapLaravelResourceGroup("people").MapLaravelApiResource("children",
            new(Show: (string person, string child) => person + ":" + child));
        app.MapLaravelGet("/link", (HttpContext ctx) =>
            ctx.RouteUrl("people.children.show", new { person = 1, child = 2 }, absolute: false));
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        Assert.Equal("42", await client.GetStringAsync("/admin/foo-bars/42"));
        Assert.Equal("/people/1/children/2", await client.GetStringAsync("/link"));
        Assert.Equal("1:2", await client.GetStringAsync("/people/1/children/2"));
    }
}
