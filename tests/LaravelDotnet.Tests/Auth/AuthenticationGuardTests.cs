using System.Security.Claims;
using LaravelDotnet.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

public sealed class AuthenticationGuardTests
{
    private sealed class Credentials : ICredentialProvider
    {
        public Task<ClaimsPrincipal?> AuthenticateAsync(IReadOnlyDictionary<string, object?> credentials, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(credentials.GetValueOrDefault("password") as string == "correct"
                ? new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "42")], "test")) : null);
        }
    }

    [Fact]
    public async Task DispatchesAuthenticationLifecycleEvents()
    {
        var authentication = new AuthenticationService();
        using var services = new ServiceCollection().AddSingleton<IAuthenticationService>(authentication).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        var events = new LaravelDotnet.Events.EventDispatcher();
        var observed = new List<string>();
        events.Listen<AuthenticationAttempting>(message => { Assert.Equal("web", message.Scheme); observed.Add("attempting"); });
        events.Listen<AuthenticationValidated>(_ => { observed.Add("validated"); });
        events.Listen<AuthenticationFailed>(_ => { observed.Add("failed"); });
        events.Listen<AuthenticationLogin>(_ => { observed.Add("login"); });
        events.Listen<AuthenticationLogout>(message => { Assert.NotNull(message.User); observed.Add("logout"); });
        var guard = new AuthenticationGuard(context, "web", events);
        var provider = new Credentials();
        Assert.False(await guard.AttemptAsync(provider, new Dictionary<string, object?> { ["password"] = "wrong" }));
        Assert.True(await guard.AttemptAsync(provider, new Dictionary<string, object?> { ["password"] = "correct" }));
        await guard.LogoutAsync();
        Assert.Equal(new[] { "attempting", "failed", "attempting", "validated", "login", "logout" }, observed);
    }

    [Fact]
    public async Task ValidatesWithoutLoginAndAttemptsThroughTheConfiguredHandler()
    {
        var authentication = new AuthenticationService();
        using var services = new ServiceCollection().AddSingleton<IAuthenticationService>(authentication).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        var guard = new AuthenticationGuard(context, "web");
        var provider = new Credentials();
        var valid = new Dictionary<string, object?> { ["password"] = "correct" };
        Assert.True(await guard.ValidateAsync(provider, valid));
        Assert.Null(authentication.User);
        Assert.True(await guard.AttemptAsync(provider, valid, remember: true));
        Assert.Equal("42", await guard.IdAsync());
        Assert.True(authentication.Remember);
        Assert.False(await guard.AttemptAsync(provider, new Dictionary<string, object?> { ["password"] = "wrong" }));
        Assert.Equal("42", await guard.IdAsync());
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => guard.AttemptAsync(provider, valid, cancellationToken: cancelled.Token));
    }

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
