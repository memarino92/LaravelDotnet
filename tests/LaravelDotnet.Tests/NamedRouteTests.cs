using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

// Ported scenarios from RoutingUrlGeneratorTest.php at the commit in tools/upstream.json.
public class NamedRouteTests(NamedRouteApp app) : IClassFixture<NamedRouteApp>
{
    // testBasicRouteGeneration
    [Fact]
    public void BuildsAbsoluteAndRelativeUrlsFromExplicitValues()
    {
        var context = app.Context();
        var parameters = new { boom = "taylor", baz = "otwell", fly = "wall" };
        Assert.Equal("https://www.foo.com:8443/app/foo/otwell/breeze/taylor?fly=wall", context.RouteUrl("bar", parameters));
        Assert.Equal("/foo/otwell/breeze/taylor?fly=wall", context.RouteUrl("bar", parameters, absolute: false));
        Assert.Equal("/?foo=bar", context.RouteUrl("home", new { foo = "bar" }, absolute: false));
    }

    [Theory]
    [InlineData(null, "/posts")]
    [InlineData("", "/posts")]
    [InlineData("0", "/posts/0")]
    [InlineData("two words", "/posts/two%20words")]
    [InlineData("åαф", "/posts/%C3%A5%CE%B1%D1%84")]
    [InlineData("a?b#c", "/posts/a%3Fb%23c")]
    public void GeneratesPathsWithOptionalBindingFields(string? post, string expected)
    {
        Assert.Equal(expected, app.Context().RouteUrl("posts.show", new { post }, absolute: false));
    }

    // testRouteParametersContainingPercentSignsAreEncoded
    [Theory]
    [InlineData("%66oo", "/posts/%2566oo")]
    [InlineData("100%", "/posts/100%25")]
    public async Task EscapesPercentSignsAndDispatchesTheGeneratedUrl(string post, string expected)
    {
        var path = app.Context().RouteUrl("posts.show", new { post }, absolute: false);
        Assert.Equal(expected, path);
        using var client = new HttpClient { BaseAddress = app.Origin };
        Assert.Equal(post, await client.GetStringAsync(path));
    }

    // RoutingUrlGeneratorTest::testBasicRouteGeneration
    [Fact]
    public void BindsPositionsInTemplateOrderAfterNamedValues()
    {
        var context = app.Context();
        Assert.Equal("/foo/taylor/breeze/otwell?fly=wall",
            context.RouteUrl("bar", ["taylor", "otwell"], absolute: false, named: new { fly = "wall" }));
        Assert.Equal("/foo/otwell/breeze/taylor",
            context.RouteUrl("bar", ["otwell"], absolute: false, named: new { boom = "taylor" }));
        Assert.Equal("/foo/taylor/breeze/otwell?wall&woz",
            context.RouteUrl("bar", ["wall", "woz"], absolute: false, named: new { boom = "otwell", baz = "taylor" }));
    }

    // RoutingUrlGeneratorTest::testUrlGenerationWithOptionalParameters
    [Fact]
    public void BindsScalarsAndTrailingOptionalValues()
    {
        var context = app.Context();
        Assert.Equal("/post/0", context.RouteUrl("post.method", 0, absolute: false));
        Assert.Equal("/post/taylor", context.RouteUrl("post.method", "taylor", absolute: false));
        Assert.Equal("/post/1/2", context.RouteUrl("post.method", [1, 2], absolute: false));
        Assert.Equal("/post/1/2", context.RouteUrl("post.method", new[] { 1, 2 }, absolute: false));
        var error = Assert.Throws<InvalidOperationException>(() => context.RouteUrl("bar", ["taylor"], absolute: false));
        Assert.Contains("Missing parameter: boom", error.Message);
    }

    // RoutingUrlGeneratorTest::testNumericQueryParametersAreUrlEncoded
    [Fact]
    public void EncodesExtraPositionsAsBareQueryEntries()
    {
        var context = app.Context();
        Assert.Equal("/?a=1&expires%3D", context.RouteUrl("home", ["expires="], absolute: false, named: new { a = 1 }));
        Assert.Equal("https://www.foo.com:8443/app/posts/taylor?foo%20bar&x%26y",
            context.RouteUrl("posts.show", ["taylor", "foo bar", "x&y"]));
    }

    // testUrlGenerationThrowsExceptionForMissingParametersWithMeaningfulMessage
    [Fact]
    public void ReportsMissingRequiredValuesEvenWhenPresentOnTheCurrentRequest()
    {
        var context = app.Context();
        context.Request.RouteValues["baz"] = "ambient";
        var error = Assert.Throws<InvalidOperationException>(() => context.RouteUrl("bar"));
        Assert.Equal("Missing required parameters for [Route: bar] [URI: foo/{baz}/breeze/{boom}] [Missing parameters: baz, boom].", error.Message);
        error = Assert.Throws<InvalidOperationException>(() => context.RouteUrl("bar", new { baz = 0, boom = "" }));
        Assert.Equal("Missing required parameter for [Route: bar] [URI: foo/{baz}/breeze/{boom}] [Missing parameter: boom].", error.Message);
    }

    // testRouteNotDefinedException
    [Fact]
    public void ReportsUnknownRouteNames()
    {
        var error = Assert.Throws<KeyNotFoundException>(() => app.Context().RouteUrl("unknown"));
        Assert.Equal("Route [unknown] not defined.", error.Message);
    }

    [Fact]
    public async Task RedirectsFromAHandlerToTheNamedPostRoute()
    {
        using var handler = new HttpClientHandler { AllowAutoRedirect = false };
        using var client = new HttpClient(handler) { BaseAddress = app.Origin };
        using var response = await client.GetAsync("/latest");
        Assert.Equal(System.Net.HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/posts/first-post", response.Headers.Location?.OriginalString);
        Assert.Equal("first-post", await client.GetStringAsync(response.Headers.Location));
    }
}

public sealed class NamedRouteApp : IAsyncLifetime
{
    private readonly WebApplication app;
    public Uri Origin => new(app.Urls.Single());

    public NamedRouteApp()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        app = builder.Build();
        app.MapLaravelGet("/", () => "home").WithName("home");
        app.MapLaravelGet("foo/{baz}/breeze/{boom}", () => "bar").WithName("bar");
        app.MapLaravelGet("post/{post}/{method?}", () => "post").WithName("post.method");
        app.MapLaravelGet("foo/{bar}/{baz:slug}", () => "foo").WithName("model.pair");
        app.MapLaravelGet("tenantPostUser/{tenant}/{post}/{user}/{method?}", () => "post").WithName("tenant.post.user");
        app.MapLaravelGet("tenantSlugPost/{tenant:slug}/{post}", () => "post").WithName("tenant.slug.post");
        app.MapLaravelGet("posts/{post:slug?}", (string? post) => post ?? "index").WithName("posts.show");
        app.MapLaravelGet("/latest", (HttpContext context) =>
            Results.LocalRedirect(context.RouteUrl("posts.show", new { post = "first-post" }, absolute: false)));
    }

    public DefaultHttpContext Context()
    {
        var context = new DefaultHttpContext { RequestServices = app.Services };
        context.Request.Scheme = "https";
        context.Request.Host = new HostString("www.foo.com", 8443);
        context.Request.PathBase = "/app";
        return context;
    }

    public Task InitializeAsync() => app.StartAsync();
    public Task DisposeAsync() => app.DisposeAsync().AsTask();
}
