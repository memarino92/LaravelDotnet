using System.Security.Claims;
using LaravelDotnet.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

public sealed class AuthenticationGuardTests
{
    private sealed class ValidatedCredentials : ICredentialProvider
    {
        public int Rehashes { get; private set; }
        public bool FailRehash { get; set; }
        public Task<ClaimsPrincipal?> AuthenticateAsync(IReadOnlyDictionary<string, object?> credentials, CancellationToken cancellationToken = default) =>
            Task.FromResult<ClaimsPrincipal?>(credentials.GetValueOrDefault("password") as string == "correct"
                ? new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "42")], "test")) : null);
        public async Task<CredentialValidationResult?> ValidateCredentialsAsync(IReadOnlyDictionary<string, object?> credentials, CancellationToken cancellationToken = default)
        {
            var principal = await AuthenticateAsync(credentials, cancellationToken);
            return principal is null ? null : new CredentialValidationResult(principal, (_, token) =>
            {
                token.ThrowIfCancellationRequested();
                if (FailRehash) throw new InvalidOperationException("rehash failed");
                Rehashes++;
                return Task.CompletedTask;
            });
        }
    }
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

    // AuthGuardTest::testLoginOnceSetsUser/testLoginOnceFailure/testSetUserFiresAuthenticatedEvent.
    [Fact]
    public async Task OnceAuthenticatesAndRehashesWithoutRequiringAnyHandler()
    {
        var context = new DefaultHttpContext(); // No authentication services registered.
        var events = new LaravelDotnet.Events.EventDispatcher();
        var observed = new List<string>();
        events.Listen<AuthenticationAttempting>(message => { Assert.False(message.Remember); observed.Add("attempting"); });
        events.Listen<AuthenticationValidated>(_ => { observed.Add("validated"); });
        events.Listen<AuthenticationAuthenticated>(_ => { observed.Add("authenticated"); });
        events.Listen<AuthenticationLogin>(_ => { observed.Add("login"); });
        var guard = new AuthenticationGuard(context, "web", events);
        var provider = new ValidatedCredentials();
        Assert.True(await guard.OnceAsync(provider, new Dictionary<string, object?> { ["password"] = "correct" }));
        Assert.Equal(1, provider.Rehashes);
        Assert.Equal("42", await guard.IdAsync());
        Assert.Same(context.User, await guard.UserAsync());
        Assert.Equal(new[] { "attempting", "validated", "authenticated" }, observed);
        Assert.False(context.Response.Headers.ContainsKey("Set-Cookie"));
    }

    [Fact]
    public async Task SuccessfulOnceDoesNotReplaceTheHandlersExistingSession()
    {
        var authentication = new AuthenticationService();
        using var services = new ServiceCollection().AddSingleton<IAuthenticationService>(authentication).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        var guard = new AuthenticationGuard(context, "web");
        var previous = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "previous")], "web"));
        await guard.LoginAsync(previous, remember: true);
        Assert.True(await guard.OnceAsync(new ValidatedCredentials(), new Dictionary<string, object?> { ["password"] = "correct" }));
        Assert.Equal("42", await guard.IdAsync());
        Assert.Same(previous, authentication.User);
        Assert.True(authentication.Remember);
        Assert.Same(guard, guard.ForgetUser());
        Assert.Same(previous, await guard.UserAsync());
        Assert.Equal(1, authentication.Reads);
    }

    [Fact]
    public async Task FailedOncePreservesTheRequestUserAndDoesNotRehash()
    {
        var context = new DefaultHttpContext();
        var events = new LaravelDotnet.Events.EventDispatcher();
        var failures = 0;
        events.Listen<AuthenticationFailed>(_ => { failures++; });
        var guard = new AuthenticationGuard(context, "web", events);
        var previous = new ClaimsPrincipal(new ClaimsIdentity("existing"));
        guard.SetUser(previous);
        var provider = new ValidatedCredentials();
        Assert.False(await guard.OnceAsync(provider, new Dictionary<string, object?> { ["password"] = "wrong" }));
        Assert.Same(previous, await guard.UserAsync());
        Assert.Same(previous, context.User);
        Assert.Equal(0, provider.Rehashes);
        Assert.Equal(1, failures);
    }

    [Fact]
    public async Task SetUserFiresAuthenticatedAndResolvesFromTheRequestCache()
    {
        var context = new DefaultHttpContext();
        var events = new LaravelDotnet.Events.EventDispatcher();
        var principal = new ClaimsPrincipal(new ClaimsIdentity("test"));
        var observed = 0;
        events.Listen<AuthenticationAuthenticated>(message => { Assert.Same(principal, message.User); Assert.Equal("web", message.Scheme); observed++; });
        var guard = new AuthenticationGuard(context, "web", events);
        Assert.Same(guard, guard.SetUser(principal));
        Assert.True(await guard.CheckAsync());
        Assert.Same(principal, context.User);
        Assert.Same(principal, await guard.UserAsync());
        Assert.Equal(1, observed);
        guard.SetUser(principal);
        Assert.Equal(2, observed);
        Assert.Throws<ArgumentNullException>(() => guard.SetUser(null!));
    }

    [Fact]
    public async Task HandlerResolutionEmitsAuthenticatedOncePerCacheFill()
    {
        var authentication = new AuthenticationService();
        using var services = new ServiceCollection().AddSingleton<IAuthenticationService>(authentication).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        var events = new LaravelDotnet.Events.EventDispatcher();
        var observed = new List<string>();
        events.Listen<AuthenticationLogin>(_ => { observed.Add("login"); });
        events.Listen<AuthenticationAuthenticated>(_ => { observed.Add("authenticated"); });
        var guard = new AuthenticationGuard(context, "web", events);
        await guard.LoginAsync(new ClaimsPrincipal(new ClaimsIdentity("test")));
        Assert.Equal(new[] { "login", "authenticated" }, observed);
        guard.ForgetUser();
        Assert.True(await guard.CheckAsync());
        Assert.True(await guard.CheckAsync());
        Assert.Equal(1, authentication.Reads);
        Assert.Equal(new[] { "login", "authenticated", "authenticated" }, observed);
    }

    [Fact]
    public async Task OnceHonorsDisabledRehashingAndPropagatesRehashFailuresBeforeSetUser()
    {
        var context = new DefaultHttpContext();
        var guard = new AuthenticationGuard(context, "web") { RehashOnLogin = false };
        var provider = new ValidatedCredentials();
        var credentials = new Dictionary<string, object?> { ["password"] = "correct" };
        Assert.True(await guard.OnceAsync(provider, credentials));
        Assert.Equal(0, provider.Rehashes);
        var previous = context.User;
        guard.RehashOnLogin = true;
        provider.FailRehash = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => guard.OnceAsync(provider, credentials));
        Assert.Same(previous, context.User);
        Assert.Same(previous, await guard.UserAsync());
    }

    [Fact]
    public async Task OnceCancellationAfterValidationDoesNotSetUserOrRehash()
    {
        using var cancelled = new CancellationTokenSource();
        var context = new DefaultHttpContext();
        var events = new LaravelDotnet.Events.EventDispatcher();
        events.Listen<AuthenticationValidated>(_ => cancelled.Cancel());
        var guard = new AuthenticationGuard(context, "web", events);
        var previous = new ClaimsPrincipal(new ClaimsIdentity("previous"));
        guard.SetUser(previous);
        var provider = new ValidatedCredentials();
        await Assert.ThrowsAsync<OperationCanceledException>(() => guard.OnceAsync(provider,
            new Dictionary<string, object?> { ["password"] = "correct" }, cancelled.Token));
        Assert.Same(previous, context.User);
        Assert.Equal(0, provider.Rehashes);
    }
}
