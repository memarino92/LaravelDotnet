using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

// Laravel RouteRegistrarTest::testCanRegisterGroupWithNamePrefix and RouteGroup::formatAs.
public class RouteNamePrefixTests
{
    [Fact]
    public async Task GroupNamesComposeVerbatimAndResolveThroughTheNormalUrlGenerator()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        var api = app.MapGroup("/api").WithNamePrefix("api.");
        api.MapLaravelGet("users", (HttpContext ctx) => ctx.CurrentRouteName()).WithName("users");
        var nested = api.MapGroup("/v2").WithNamePrefix("v2-");
        nested.MapLaravelGet("users/{id}", (HttpContext ctx) => ctx.CurrentRouteName()).AppendName("users").AppendName(".show");
        nested.MapLaravelGet("unnamed", (HttpContext ctx) => ctx.CurrentRouteName() ?? "unnamed");
        app.MapLaravelGet("/link", (HttpContext ctx) => ctx.RouteUrl("api.v2-users.show", new { id = 5 }, absolute: false));
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        Assert.Equal("api.users", await client.GetStringAsync("/api/users"));
        Assert.Equal("api.v2-users.show", await client.GetStringAsync("/api/v2/users/5"));
        Assert.Equal("/api/v2/users/5", await client.GetStringAsync("/link"));
        Assert.Equal("unnamed", await client.GetStringAsync("/api/v2/unnamed"));
    }
}
