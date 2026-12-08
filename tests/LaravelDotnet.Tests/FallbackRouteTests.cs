using System.Net;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

// Laravel tests/Integration/Routing/FallbackRouteTest.php
public class FallbackRouteTests
{
    [Fact]
    public async Task FallbackRespectsGroupBoundariesAndOrdinaryCatchAllPrecedence()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        var group = app.MapGroup("/prefix");
        group.MapLaravelFallback((string? fallbackPlaceholder) => Results.Text(fallbackPlaceholder, statusCode: 404));
        group.MapLaravelGet("one", () => "one");
        group.MapLaravelGet("files/{**any}", (string any) => $"wildcard:{any}");
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        Assert.Equal("one", await client.GetStringAsync("/prefix/one"));
        Assert.Equal("wildcard:index.xml", await client.GetStringAsync("/prefix/files/index.xml"));
        using var missing = await client.GetAsync("/prefix/non-existing/with/multiple/segments");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("non-existing/with/multiple/segments", await missing.Content.ReadAsStringAsync());
        using var outside = await client.GetAsync("/non-existing");
        Assert.Equal(HttpStatusCode.NotFound, outside.StatusCode);
        Assert.Equal("", await outside.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task RootFallbackHandlesGetAndHeadAndLeavesPostToItsOwnRoute()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.MapLaravelFallback((HttpContext context) =>
        {
            context.Response.Headers["X-Fallback"] = "true";
            return Results.Text("fallback", statusCode: 404);
        });
        app.MapLaravelPost("/jobs", () => "accepted");
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var missing = await client.GetAsync("/non-existing");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("fallback", await missing.Content.ReadAsStringAsync());
        using var head = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, "/non-existing"));
        Assert.Equal(HttpStatusCode.NotFound, head.StatusCode);
        Assert.Equal("true", head.Headers.GetValues("X-Fallback").Single());
        using var post = await client.PostAsync("/jobs", null);
        Assert.Equal("accepted", await post.Content.ReadAsStringAsync());
        using var other = await client.PostAsync("/non-existing", null);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, other.StatusCode);
        Assert.False(other.Headers.Contains("X-Fallback"));
    }
}
