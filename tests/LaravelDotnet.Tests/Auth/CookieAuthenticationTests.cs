using System.Net;
using AuthenticationManager = LaravelDotnet.Auth.AuthenticationManager;
using System.Security.Claims;
using LaravelDotnet.Auth;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

public sealed class CookieAuthenticationTests
{
    private sealed class RequestCredentials : ICredentialProvider
    {
        public Task<ClaimsPrincipal?> AuthenticateAsync(IReadOnlyDictionary<string, object?> credentials,
            CancellationToken cancellationToken = default) => Task.FromResult<ClaimsPrincipal?>(
                new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "42")], "web")));
    }
    [Fact]
    public async Task CookieGuardsAuthenticateSubsequentRequestsAndSignOut()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddAuthentication("web").AddCookie("web", options =>
        {
            options.Cookie.Name = "laraveldotnet_test";
            options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = 401; return Task.CompletedTask; };
        });
        builder.Services.AddLaravelAuthentication();
        builder.Services.AddLaravelAuthorization((_, gate) => gate.Define("view", (_, _) => true));
        await using var app = builder.Build();
        app.UseAuthentication();
        app.MapGet("/basic", async (AuthenticationManager manager) =>
            await manager.Guard("web").BasicAsync(new RequestCredentials()) ?? Results.Text("basic"));
        app.MapGet("/once-basic", async (AuthenticationManager manager) =>
            await manager.Guard("web").OnceBasicAsync(new RequestCredentials()) ?? Results.Text("once-basic"));
        app.MapPost("/once", async (AuthenticationManager manager, HttpContext context) =>
        {
            var guard = manager.Guard("web");
            await guard.OnceAsync(new RequestCredentials(), new Dictionary<string, object?>());
            return Results.Text((await guard.IdAsync()) + ":" + context.User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        });
        app.MapPost("/login", async (AuthenticationManager manager) =>
        {
            var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "42")], "web"));
            await manager.Guard("web").LoginAsync(user, remember: true);
            return Results.NoContent();
        });
        app.MapGet("/user", async (AuthenticationManager manager) => await manager.Guard("web").IdAsync() ?? "guest");
        app.MapGet("/protected", () => "allowed").WithAbility("view");
        app.MapGet("/authenticated", async (AuthenticationManager manager) => await manager.Guard().IdAsync())
            .WithAuthentication("web");
        app.MapPost("/logout", async (AuthenticationManager manager) =>
        {
            await manager.Guard("web").LogoutAsync();
            return Results.NoContent();
        });
        await app.StartAsync();
        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(app.Urls.Single()) };
        Assert.Equal("guest", await client.GetStringAsync("/user"));
        using (var challenge = await client.GetAsync("/basic"))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, challenge.StatusCode);
            Assert.Equal("Basic", Assert.Single(challenge.Headers.WwwAuthenticate).Scheme);
            Assert.False(challenge.Headers.Contains("Set-Cookie"));
        }
        using (var request = new HttpRequestMessage(HttpMethod.Get, "/once-basic"))
        {
            request.Headers.Authorization = new("Basic", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("user:secret")));
            using var response = await client.SendAsync(request);
            Assert.Equal("once-basic", await response.Content.ReadAsStringAsync());
            Assert.False(response.Headers.Contains("Set-Cookie"));
        }
        Assert.Equal("guest", await client.GetStringAsync("/user"));
        using (var once = await client.PostAsync("/once", null))
        {
            Assert.Equal("42:42", await once.Content.ReadAsStringAsync());
            Assert.False(once.Headers.Contains("Set-Cookie"));
        }
        Assert.Equal("guest", await client.GetStringAsync("/user"));
        using (var unauthenticated = await client.GetAsync("/authenticated"))
            Assert.Equal(HttpStatusCode.Unauthorized, unauthenticated.StatusCode);
        using (var denied = await client.GetAsync("/protected"))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using (var login = await client.PostAsync("/login", null))
        {
            Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            Assert.Contains(login.Headers.GetValues("Set-Cookie"), cookie =>
                cookie.Contains("laraveldotnet_test=", StringComparison.Ordinal) && cookie.Contains("expires=", StringComparison.OrdinalIgnoreCase));
        }
        Assert.Equal("42", await client.GetStringAsync("/user"));
        Assert.Equal("42", await client.GetStringAsync("/authenticated"));
        Assert.Equal("allowed", await client.GetStringAsync("/protected"));
        using var logout = await client.PostAsync("/logout", null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        Assert.Equal("guest", await client.GetStringAsync("/user"));
        using var deniedAgain = await client.GetAsync("/protected");
        Assert.Equal(HttpStatusCode.Forbidden, deniedAgain.StatusCode);
        using var basicRequest = new HttpRequestMessage(HttpMethod.Get, "/basic");
        basicRequest.Headers.Authorization = new("Basic", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("user:secret")));
        using var basicLogin = await client.SendAsync(basicRequest);
        Assert.Equal("basic", await basicLogin.Content.ReadAsStringAsync());
        Assert.True(basicLogin.Headers.Contains("Set-Cookie"));
        Assert.Equal("42", await client.GetStringAsync("/user"));
    }
}
