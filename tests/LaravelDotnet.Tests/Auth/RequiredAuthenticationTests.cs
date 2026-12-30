using System.Security.Claims;
using LaravelDotnet.Auth;
using LaravelDotnet.Events;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// AuthGuardTest authenticate and hasUser cases, backed by GuardHelpers.
public sealed class RequiredAuthenticationTests
{
    private sealed class Handler : IAuthenticationService
    {
        public ClaimsPrincipal? Principal { get; set; }
        public Exception? Error { get; set; }
        public int Reads { get; private set; }
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme)
        {
            Reads++; Assert.Equal("web", scheme);
            if (Error is not null) throw Error;
            return Task.FromResult(Principal is null ? AuthenticateResult.NoResult() : AuthenticateResult.Success(new AuthenticationTicket(Principal, "web")));
        }
        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties) => throw new InvalidOperationException();
        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) { Principal = null; return Task.CompletedTask; }
        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new InvalidOperationException();
        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new InvalidOperationException();
    }
    private static ClaimsPrincipal Principal() => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "42")], "web"));

    [Fact]
    public async Task HasUserInspectsCacheWithoutResolvingHandlerOrHttpContextUser()
    {
        var context = new DefaultHttpContext { User = Principal() }; var guard = new AuthenticationGuard(context);
        Assert.False(guard.HasUser); // No handler services are even registered.
        var principal = Principal(); guard.SetUser(principal);
        Assert.True(guard.HasUser); Assert.Same(principal, await guard.AuthenticateAsync());
        guard.ForgetUser(); Assert.False(guard.HasUser); Assert.Same(principal, context.User);
    }
    [Fact]
    public async Task RequiredAuthenticationResolvesAndCachesPrincipalAndEmitsAuthenticatedOnce()
    {
        var handler = new Handler { Principal = Principal() };
        using var services = new ServiceCollection().AddSingleton<IAuthenticationService>(handler).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services }; var original = context.User;
        var events = new EventDispatcher(); var authenticated = 0;
        events.Listen<AuthenticationAuthenticated>(message => { authenticated++; Assert.Same(handler.Principal, message.User); });
        var guard = new AuthenticationGuard(context, "web", events);
        Assert.False(guard.HasUser); Assert.Equal(0, handler.Reads);
        Assert.Same(handler.Principal, await guard.AuthenticateAsync()); Assert.True(guard.HasUser);
        Assert.Same(handler.Principal, await guard.AuthenticateAsync());
        Assert.Equal(1, handler.Reads); Assert.Equal(1, authenticated); Assert.Same(original, context.User);
        guard.ForgetUser(); Assert.False(guard.HasUser);
        Assert.Same(handler.Principal, await guard.AuthenticateAsync());
        Assert.Equal(2, handler.Reads); Assert.Equal(2, authenticated);
    }
    [Fact]
    public async Task MissingUserThrowsUnauthenticatedWithoutChallengingOrReplacingRequestUser()
    {
        var handler = new Handler();
        using var services = new ServiceCollection().AddSingleton<IAuthenticationService>(handler).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services }; var original = context.User;
        var guard = new AuthenticationGuard(context, "web");
        var exception = await Assert.ThrowsAsync<AuthenticationRequiredException>(() => guard.AuthenticateAsync());
        Assert.Equal("Unauthenticated.", exception.Message); Assert.Equal(401, exception.Status);
        Assert.False(guard.HasUser); Assert.Same(original, context.User);
        await Assert.ThrowsAsync<AuthenticationRequiredException>(() => guard.AuthenticateAsync());
        Assert.Equal(1, handler.Reads);
    }
    [Fact]
    public async Task HandlerFailuresPropagateAndDoNotCacheResolution()
    {
        var expected = new InvalidOperationException("handler failed"); var handler = new Handler { Error = expected };
        using var services = new ServiceCollection().AddSingleton<IAuthenticationService>(handler).BuildServiceProvider();
        var guard = new AuthenticationGuard(new DefaultHttpContext { RequestServices = services }, "web");
        Assert.Same(expected, await Assert.ThrowsAsync<InvalidOperationException>(() => guard.AuthenticateAsync()));
        Assert.False(guard.HasUser);
        handler.Error = null; handler.Principal = Principal();
        Assert.Same(handler.Principal, await guard.AuthenticateAsync()); Assert.Equal(2, handler.Reads);
    }
    [Fact]
    public async Task LogoutClearsRequiredUserAndCachedPresence()
    {
        var handler = new Handler { Principal = Principal() };
        using var services = new ServiceCollection().AddSingleton<IAuthenticationService>(handler).BuildServiceProvider();
        var guard = new AuthenticationGuard(new DefaultHttpContext { RequestServices = services }, "web");
        await guard.AuthenticateAsync(); Assert.True(guard.HasUser);
        await guard.LogoutAsync(); Assert.False(guard.HasUser);
        await Assert.ThrowsAsync<AuthenticationRequiredException>(() => guard.AuthenticateAsync());
        Assert.Equal(1, handler.Reads);
    }
}
