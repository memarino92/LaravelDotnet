using System.Net.Http.Json;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

public class NamedRouteLookupTests
{
    // Laravel RouteCollectionTest::testHasNameRouteMethod and Router::has.
    [Fact]
    public async Task ChecksAllRequestedNamesAcrossTheRouteCollection()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.MapLaravelGet("/users", () => "users").WithName("users");
        app.MapLaravelGet("/posts/{post}", (string post) => post).WithName("posts");
        app.MapLaravelGet("/books/{book}", (string book) => book);
        app.MapGroup("/admin").WithNamePrefix("admin.").MapLaravelGet("/status", () => "ok").WithName("status");
        app.MapLaravelGet("/lookup", (HttpContext ctx, string[] names) => ctx.HasNamedRoute(names));
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        Assert.True(await client.GetFromJsonAsync<bool>("/lookup?names=users"));
        Assert.True(await client.GetFromJsonAsync<bool>("/lookup?names=posts"));
        Assert.False(await client.GetFromJsonAsync<bool>("/lookup?names=article"));
        Assert.False(await client.GetFromJsonAsync<bool>("/lookup?names=books"));
        Assert.False(await client.GetFromJsonAsync<bool>("/lookup?names=Users"));
        Assert.True(await client.GetFromJsonAsync<bool>("/lookup?names=users&names=admin.status"));
        Assert.False(await client.GetFromJsonAsync<bool>("/lookup?names=users&names=missing"));
        Assert.True(await client.GetFromJsonAsync<bool>("/lookup"));
    }
}
