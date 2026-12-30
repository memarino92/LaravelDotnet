using System.Net;
using System.Security.Claims;
using LaravelDotnet.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;
using Microsoft.Extensions.DependencyInjection;

namespace LaravelDotnet.Tests.Auth;

// RedirectIfAuthenticatedTest named/slugs/fallback/guest integration cases.
public sealed class GuestEndpointTests
{
    [Theory]
    [InlineData("named-dashboard", "/named-dashboard")]
    [InlineData("named-home", "/named-home")]
    [InlineData("dashboard", "/dashboard")]
    [InlineData("home", "/home")]
    [InlineData("none", "/")]
    [InlineData("both-named", "/named-dashboard")]
    [InlineData("named-before-slug", "/named-home")]
    [InlineData("post-dashboard", "/")]
    public async Task DefaultRedirectFollowsLaravelNamedAndGetPathPrecedence(string routes, string expected)
    {
        var builder = Builder(); await using var app = builder.Build(); app.UseAuthentication();
        var calls = 0; app.MapGet("/login", () => { calls++; return "Login Form"; }).WithGuest();
        if (routes is "named-dashboard" or "both-named") app.MapGet("/named-dashboard", () => "dashboard").WithName("dashboard");
        if (routes is "named-home" or "both-named" or "named-before-slug") app.MapGet("/named-home", () => "home").WithName("home");
        if (routes is "dashboard" or "named-before-slug") app.MapGet("/dashboard", () => "dashboard");
        if (routes == "home") app.MapGet("/home", () => "home");
        if (routes == "post-dashboard") app.MapPost("/dashboard", () => "dashboard");
        await app.StartAsync(); using var client = Client(app); client.DefaultRequestHeaders.Add("X-User", "web");
        using var response = await client.GetAsync("/login");
        Assert.Equal(HttpStatusCode.Found, response.StatusCode); Assert.Equal(expected, response.Headers.Location!.OriginalString);
        Assert.Equal(0, calls); Assert.False(response.Headers.Contains("Set-Cookie"));
    }
    [Fact]
    public async Task GuestsReachHandlerWithoutRedirectOrChallenge()
    {
        var builder = Builder(); await using var app = builder.Build(); app.UseAuthentication();
        app.MapGet("/login", () => "Login Form").WithGuest(); await app.StartAsync(); using var client = Client(app);
        using var response = await client.GetAsync("/login"); Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Login Form", await response.Content.ReadAsStringAsync()); Assert.Null(response.Headers.Location);
    }
    [Fact]
    public async Task MultipleSchemesRejectFirstAuthenticatedGuardAndCustomResultReceivesContext()
    {
        var builder = Builder(); await using var app = builder.Build(); app.UseAuthentication();
        app.MapGet("/login", () => "guest").WithGuest(context => Results.Text(context.Request.Path, statusCode: 409), "web", "api");
        await app.StartAsync(); using var client = Client(app);
        client.DefaultRequestHeaders.Add("X-User", "api");
        using var response = await client.GetAsync("/login"); Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("/login", await response.Content.ReadAsStringAsync());
    }
    [Fact]
    public async Task AuthenticationOnUnselectedSchemeDoesNotBlockGuestEndpoint()
    {
        var builder = Builder(); await using var app = builder.Build(); app.UseAuthentication();
        app.MapGet("/login", () => "guest").WithGuest("api"); await app.StartAsync(); using var client = Client(app);
        client.DefaultRequestHeaders.Add("X-User", "web"); Assert.Equal("guest", await client.GetStringAsync("/login"));
    }
    [Fact]
    public async Task DefaultRedirectRetainsPathBase()
    {
        var builder = Builder(); await using var app = builder.Build(); app.UsePathBase("/app"); app.UseAuthentication();
        app.MapGet("/login", () => "guest").WithGuest(); app.MapGet("/dashboard", () => "dashboard");
        await app.StartAsync(); using var client = Client(app); client.DefaultRequestHeaders.Add("X-User", "web");
        using var response = await client.GetAsync("/app/login"); Assert.Equal("/app/dashboard", response.Headers.Location!.OriginalString);
    }
    private static WebApplicationBuilder Builder()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddAuthentication("web").AddRequestGuard("web", context => User(context, "web"))
            .AddRequestGuard("api", context => User(context, "api"));
        builder.Services.AddLaravelAuthentication(); return builder;
    }
    private static ClaimsPrincipal? User(HttpContext context, string scheme) => context.Request.Headers["X-User"] == scheme
        ? new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, scheme)], scheme)) : null;
    private static HttpClient Client(WebApplication app) => new(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(app.Urls.Single()) };
}
