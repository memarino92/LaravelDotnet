using System.Net;
using System.Security.Claims;
using LaravelDotnet.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using AuthenticationManager = LaravelDotnet.Auth.AuthenticationManager;

namespace LaravelDotnet.Tests.Auth;

// RequestGuard::user callback behavior and AuthGuardTest cached-user cases.
public sealed class RequestGuardTests
{
    private sealed class RequestIdentity { public string Id { get; } = Guid.NewGuid().ToString(); }
    private static ClaimsPrincipal Principal(string name) => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, name)], "request"));
    private static ServiceProvider Services(Func<HttpContext, CancellationToken, Task<ClaimsPrincipal?>> resolve) =>
        new ServiceCollection().AddLogging().AddAuthentication("request").AddRequestGuard("request", resolve).Services.BuildServiceProvider();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CallbackReceivesContextAndResultIsCachedByHandlerPerRequest(bool authenticated)
    {
        var calls = 0; var principal = Principal("42"); HttpContext? observed = null;
        using var services = Services((context, _) => { calls++; observed = context; return Task.FromResult(authenticated ? principal : null); });
        using var scope = services.CreateScope(); var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        var guard = new AuthenticationGuard(context, "request");
        Assert.Equal(authenticated, await guard.CheckAsync()); Assert.Same(context, observed);
        Assert.Equal(authenticated, guard.HasUser);
        if (authenticated) Assert.Same(principal, await guard.AuthenticateAsync());
        guard.ForgetUser(); Assert.Equal(authenticated, await guard.CheckAsync());
        Assert.Equal(1, calls); // ASP.NET handler caches its authentication task, including NoResult.
    }
    [Fact]
    public async Task NamedSchemesKeepSeparateCallbacks()
    {
        var services = new ServiceCollection(); services.AddLogging();
        services.AddAuthentication().AddRequestGuard("first", _ => Principal("first"))
            .AddRequestGuard("second", _ => Principal("second"));
        using var root = services.BuildServiceProvider(); using var scope = root.CreateScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        Assert.Equal("first", (await new AuthenticationGuard(context, "first").UserAsync())!.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        Assert.Equal("second", (await new AuthenticationGuard(context, "second").UserAsync())!.FindFirst(ClaimTypes.NameIdentifier)!.Value);
    }
    [Fact]
    public async Task RequestCancellationIsPassedToCallbackAndCheckedAfterItReturns()
    {
        using var cancellation = new CancellationTokenSource();
        using var services = Services((_, token) =>
        {
            Assert.Equal(cancellation.Token, token); cancellation.Cancel(); return Task.FromResult<ClaimsPrincipal?>(Principal("42"));
        });
        using var scope = services.CreateScope(); var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider, RequestAborted = cancellation.Token };
        var guard = new AuthenticationGuard(context, "request");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => guard.UserAsync()); Assert.False(guard.HasUser);
    }
    [Fact]
    public async Task CallbackErrorsPropagateWithoutAuthenticating()
    {
        using var services = Services((_, _) => throw new InvalidOperationException("lookup failed"));
        using var scope = services.CreateScope(); var guard = new AuthenticationGuard(new DefaultHttpContext { RequestServices = scope.ServiceProvider }, "request");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => guard.UserAsync());
        Assert.Equal("lookup failed", error.Message); Assert.False(guard.HasUser);
    }
    [Fact]
    public async Task HttpRequestsUseScopedServicesChallengeGuestsAndNeverIssueCookies()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddScoped<RequestIdentity>();
        builder.Services.AddAuthentication("request").AddRequestGuard("request", context =>
            context.Request.Headers["X-User"] == "allowed" ? Principal(context.RequestServices.GetRequiredService<RequestIdentity>().Id) : null);
        builder.Services.AddLaravelAuthentication();
        await using var app = builder.Build(); app.UseAuthentication();
        app.MapGet("/user", async (AuthenticationManager manager, HttpContext context) =>
        {
            var id = await manager.Guard().IdAsync();
            Assert.Equal(id, context.User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
            return id;
        }).WithAuthentication("request");
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var guest = await client.GetAsync("/user"); Assert.Equal(HttpStatusCode.Unauthorized, guest.StatusCode);
        client.DefaultRequestHeaders.Add("X-User", "allowed");
        using var first = await client.GetAsync("/user"); using var second = await client.GetAsync("/user");
        Assert.Equal(HttpStatusCode.OK, first.StatusCode); Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        Assert.NotEqual(await first.Content.ReadAsStringAsync(), await second.Content.ReadAsStringAsync());
        Assert.False(first.Headers.Contains("Set-Cookie")); Assert.False(second.Headers.Contains("Set-Cookie"));
    }
}
