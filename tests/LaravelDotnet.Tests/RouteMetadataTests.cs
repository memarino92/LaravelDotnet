using System.Net.Http.Json;
using System.Text.Json;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

public class RouteMetadataTests
{
    // RouteRegistrarTest covers per-route additions, nested group inheritance, list replacement and setMetadata.
    [Fact]
    public async Task MergesNestedGroupsAndAllowsRoutesToReplaceMetadata()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        var head = new Dictionary<string, object?>
        {
            ["title"] = "Outer", ["description"] = "Outer description", ["robots"] = new[] { "index", "follow" }
        };
        var outer = app.MapGroup("/outer").WithRouteMetadata(new Dictionary<string, object?> { ["head"] = head });
        head["title"] = "Changed after registration";
        var inner = outer.MapGroup("/inner").WithRouteMetadata(Head("author", "Taylor"));
        inner.MapLaravelGet("/users", (HttpContext ctx) => Results.Json(ctx.GetRouteMetadata("head")))
            .WithRouteMetadata(Head("title", "Inner")).WithRouteMetadata(Head("robots", new[] { "noindex" }));
        inner.MapLaravelGet("/clear", (HttpContext ctx) => Results.Json(ctx.GetRouteMetadata("head")))
            .WithRouteMetadata(new Dictionary<string, object?> { ["head"] = Array.Empty<string>() });
        inner.MapLaravelGet("/replace", (HttpContext ctx) => Results.Json(ctx.GetRouteMetadata()))
            .SetRouteMetadata(Head("title", "Replaced"));
        outer.MapLaravelGet("/original", (HttpContext ctx) =>
        {
            var copy = (Dictionary<string, object?>)ctx.GetRouteMetadata("head")!;
            copy["title"] = "Changed in handler";
            return ctx.GetRouteMetadata("head.title") as string;
        });
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var metadata = await client.GetFromJsonAsync<JsonElement>("/outer/inner/users");
        Assert.Equal("Inner", metadata.GetProperty("title").GetString());
        Assert.Equal("Outer description", metadata.GetProperty("description").GetString());
        Assert.Equal("Taylor", metadata.GetProperty("author").GetString());
        Assert.Equal(new[] { "noindex" }, metadata.GetProperty("robots").Deserialize<string[]>());
        Assert.Empty((await client.GetFromJsonAsync<JsonElement>("/outer/inner/clear")).EnumerateArray());
        var replaced = await client.GetFromJsonAsync<JsonElement>("/outer/inner/replace");
        Assert.Equal("Replaced", Assert.Single(replaced.GetProperty("head").EnumerateObject()).Value.GetString());
        Assert.Equal("Outer", await client.GetStringAsync("/outer/original"));
    }

    [Fact]
    public void ReturnsEmptyMetadataAndExplicitFallbackWithoutARoute()
    {
        var context = new DefaultHttpContext();
        Assert.Empty(context.GetRouteMetadata());
        Assert.Equal("default", context.GetRouteMetadata("head.title", "default"));
    }

    private static Dictionary<string, object?> Head(string key, object? value) =>
        new() { ["head"] = new Dictionary<string, object?> { [key] = value } };
}
