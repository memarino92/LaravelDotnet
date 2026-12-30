using System.Security.Claims;
using LaravelDotnet.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

public sealed class AuthenticationGuardTests
{
    private sealed class AuthenticationService : IAuthenticationService
    {
        public ClaimsPrincipal? User { get; private set; }
        public int Reads { get; private set; }
        public bool Remember { get; private set; }
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme)
        {
            Reads++;
            return Task.FromResult(User is null ? AuthenticateResult.NoResult() :
                AuthenticateResult.Success(new AuthenticationTicket(User, scheme ?? "default")));
        }
        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
        { User = principal; Remember = properties?.IsPersistent == true; return Task.CompletedTask; }
        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        { User = null; return Task.CompletedTask; }
        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
    }

    [Fact]
    public async Task ResolvesCachesSignsInAndSignsOutThroughAspNetHandlers()
    {
        var authentication = new AuthenticationService();
        using var provider = new ServiceCollection().AddSingleton<IAuthenticationService>(authentication).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = provider };
        var manager = new AuthenticationManager(new HttpContextAccessor { HttpContext = context });
        var guard = manager.Guard("web");
        Assert.Same(guard, manager.Guard("web"));
        Assert.True(await guard.GuestAsync());
        Assert.Null(await guard.UserAsync());
        Assert.Equal(1, authentication.Reads);
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "42")], "test"));
        await guard.LoginAsync(user, remember: true);
        Assert.True(authentication.Remember);
        Assert.True(await guard.CheckAsync());
        Assert.Equal("42", await guard.IdAsync());
        Assert.Same(user, context.User);
        await guard.LogoutAsync();
        Assert.True(await guard.GuestAsync());
        Assert.False(context.User.Identity!.IsAuthenticated);
    }
}
