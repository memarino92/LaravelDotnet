using System.Net;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

// Laravel RoutingRouteTest::testWherePatternsProperlyFilter and RouteRegistrarTest::testWhere*Registration.
public class RouteConstraintTests
{
    [Fact]
    public async Task ConstraintsParticipateInSelectionAndGroupRulesCanBeOverridden()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.MapLaravelGet("/foo/{bar?}", (string? bar) => bar ?? "omitted").WhereNumber("bar").WithName("numeric");
        app.MapLaravelGet("/foo/{bar}", () => "other");
        app.MapLaravelGet("/link", (HttpContext ctx) => ctx.RouteUrl("numeric", new { bar = "abc" }, absolute: false));
        var group = app.MapGroup("/api/{tenant}").WhereAlpha("tenant");
        group.MapLaravelGet("/{version}/{slug}", () => "match").WhereAlphaNumeric("version", "slug");
        group.MapLaravelGet("/special", () => "override").WhereIn("tenant", "one", "two");
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        Assert.Equal("123", await client.GetStringAsync("/foo/123"));
        Assert.Equal("omitted", await client.GetStringAsync("/foo"));
        Assert.Equal("other", await client.GetStringAsync("/foo/123abc"));
        Assert.Equal("/foo/abc", await client.GetStringAsync("/link"));
        Assert.Equal("match", await client.GetStringAsync("/api/abc/v2/Slug3"));
        Assert.Equal("override", await client.GetStringAsync("/api/one/special"));
        foreach (var path in new[] { "/api/abc/special", "/api/ONE/special", "/api/123/v2/slug", "/api/abc/2/a-b" })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    [Theory]
    [InlineData("ulid", "01ARZ3NDEKTSV4RRFFQ69G5FAV", true)]
    [InlineData("ulid", "01ARZ3NDEKTSV4RRFFQ69G5FA", false)]
    [InlineData("ulid", "01ARZ3NDEKTSV4RRFFQ69G5FAI", false)]
    [InlineData("ulid", "81ARZ3NDEKTSV4RRFFQ69G5FAV", false)]
    [InlineData("uuid", "2cd90b6d-3c34-4a0a-9d0d-9d0b7b1a2e6f", true)]
    [InlineData("uuid", "2CD90B6D-3C34-4A0A-9D0D-9D0B7B1A2E6F", true)]
    [InlineData("uuid", "2cd90b6d3c344a0a9d0d9d0b7b1a2e6f", false)]
    [InlineData("uuid", "2cd90b6d-3c34-4a0a-9d0d-9d0b7b1a2e6", false)]
    public async Task MatchesLaravelIdentifierExamples(string kind, string value, bool matches)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.MapLaravelGet("/uuid/{id}", () => "matched").WhereUuid("id");
        app.MapLaravelGet("/ulid/{id}", () => "matched").WhereUlid("id");
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var response = await client.GetAsync($"/{kind}/{value}");
        Assert.Equal(matches ? HttpStatusCode.OK : HttpStatusCode.NotFound, response.StatusCode);
    }
}
