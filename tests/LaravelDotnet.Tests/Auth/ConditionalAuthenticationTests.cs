using System.Security.Claims;
using LaravelDotnet.Auth;
using LaravelDotnet.Events;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// AuthGuardTest attemptWhen callbacks and SessionGuard::shouldLogin ordering/short-circuit behavior.
public sealed class ConditionalAuthenticationTests
{
    private sealed class Provider(List<string> observed) : ICredentialProvider
    {
        public int Rehashes { get; private set; }
        public Task<ClaimsPrincipal?> AuthenticateAsync(IReadOnlyDictionary<string, object?> credentials, CancellationToken cancellationToken = default) =>
            Task.FromResult<ClaimsPrincipal?>(credentials.GetValueOrDefault("password") as string == "correct" ? Principal("42") : null);
        public async Task<CredentialValidationResult?> ValidateCredentialsAsync(IReadOnlyDictionary<string, object?> credentials, CancellationToken cancellationToken = default)
        {
            observed.Add("verify");
            var principal = await AuthenticateAsync(credentials, cancellationToken);
            return principal is null ? null : new CredentialValidationResult(principal, (_, token) =>
            {
                token.ThrowIfCancellationRequested();
                Rehashes++; observed.Add("rehash"); return Task.CompletedTask;
            });
        }
    }
    private sealed class AuthenticationService(List<string> observed) : IAuthenticationService
    {
        public ClaimsPrincipal? User { get; private set; }
        public int SignIns { get; private set; }
        public bool Remember { get; private set; }
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
            Task.FromResult(User is null ? AuthenticateResult.NoResult() : AuthenticateResult.Success(new AuthenticationTicket(User, scheme ?? "web")));
        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
        { observed.Add("handler"); User = principal; SignIns++; Remember = properties?.IsPersistent == true; return Task.CompletedTask; }
        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
    }
    private sealed class Fixture : IDisposable
    {
        public List<string> Observed { get; } = [];
        public Provider Provider { get; }
        public AuthenticationService Authentication { get; }
        public EventDispatcher Events { get; } = new();
        public DefaultHttpContext Context { get; }
        public AuthenticationGuard Guard { get; }
        private readonly ServiceProvider services;
        public Fixture()
        {
            Provider = new(Observed);
            Authentication = new(Observed);
            services = new ServiceCollection().AddSingleton<IAuthenticationService>(Authentication).BuildServiceProvider();
            Context = new() { RequestServices = services };
            Events.Listen<AuthenticationAttempting>(_ => { Observed.Add("attempting"); });
            Events.Listen<AuthenticationValidated>(_ => { Observed.Add("validated"); });
            Events.Listen<AuthenticationFailed>(_ => { Observed.Add("failed"); });
            Events.Listen<AuthenticationLogin>(_ => { Observed.Add("login"); });
            Guard = new(Context, "web", Events);
        }
        public void Dispose() => services.Dispose();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConditionRunsAfterValidationAndBeforeRehashOrLogin(bool allowed)
    {
        using var fixture = new Fixture();
        Assert.Equal(allowed, await fixture.Guard.AttemptWhenAsync(fixture.Provider, Credentials(), (principal, guard) =>
        {
            Assert.Equal("42", principal.FindFirst(ClaimTypes.NameIdentifier)!.Value);
            Assert.Same(fixture.Guard, guard);
            fixture.Observed.Add("condition");
            return allowed;
        }, remember: true));
        Assert.Equal(allowed ? new[] { "attempting", "verify", "validated", "condition", "rehash", "handler", "login" }
            : new[] { "attempting", "verify", "validated", "condition", "failed" }, fixture.Observed);
        Assert.Equal(allowed ? 1 : 0, fixture.Provider.Rehashes);
        Assert.Equal(allowed, fixture.Authentication.Remember);
    }

    [Fact]
    public async Task CallbackCollectionsShortCircuitOnFirstRejection()
    {
        using var fixture = new Fixture();
        Func<ClaimsPrincipal, AuthenticationGuard, bool>[] conditions =
        [(_, _) => { fixture.Observed.Add("first"); return true; },
            (_, _) => { fixture.Observed.Add("second"); return false; },
            (_, _) => throw new InvalidOperationException("must not run")];
        Assert.False(await fixture.Guard.AttemptWhenAllAsync(fixture.Provider, Credentials(), conditions));
        Assert.Equal(new[] { "attempting", "verify", "validated", "first", "second", "failed" }, fixture.Observed);
        Assert.Equal(0, fixture.Provider.Rehashes);
        Assert.Equal(0, fixture.Authentication.SignIns);
    }

    [Fact]
    public async Task InvalidCredentialsDoNotEnumerateConditions()
    {
        using var fixture = new Fixture();
        var credentials = Credentials(); credentials["password"] = "wrong";
        IEnumerable<Func<ClaimsPrincipal, AuthenticationGuard, bool>> Conditions()
        {
            fixture.Observed.Add("enumerated");
            yield return (_, _) => true;
        }
        Assert.False(await fixture.Guard.AttemptWhenAllAsync(fixture.Provider, credentials, Conditions()));
        Assert.Equal(new[] { "attempting", "verify", "failed" }, fixture.Observed);
    }

    [Fact]
    public async Task AsyncConditionsReceiveTheGuardAndTokenAndRunSequentially()
    {
        using var fixture = new Fixture();
        using var cancelled = new CancellationTokenSource();
        Func<ClaimsPrincipal, AuthenticationGuard, CancellationToken, Task<bool>>[] conditions =
        [async (principal, guard, token) =>
        {
            await Task.Yield();
            Assert.Same(fixture.Guard, guard);
            Assert.Equal(cancelled.Token, token);
            Assert.Equal("42", principal.FindFirst(ClaimTypes.NameIdentifier)!.Value);
            fixture.Observed.Add("first"); return true;
        }, async (_, _, _) => { await Task.Yield(); fixture.Observed.Add("second"); return true; }];
        Assert.True(await fixture.Guard.AttemptWhenAllAsync(fixture.Provider, Credentials(), conditions, cancellationToken: cancelled.Token));
        Assert.Equal(new[] { "attempting", "verify", "validated", "first", "second", "rehash", "handler", "login" }, fixture.Observed);
    }

    [Fact]
    public async Task AsyncSinglePredicateCanRejectWithoutWritingOrSigningIn()
    {
        using var fixture = new Fixture();
        Assert.False(await fixture.Guard.AttemptWhenAsync(fixture.Provider, Credentials(), async (_, _, _) =>
        { await Task.Yield(); return false; }));
        Assert.Equal(0, fixture.Provider.Rehashes);
        Assert.Equal(0, fixture.Authentication.SignIns);
        Assert.Equal("failed", fixture.Observed[^1]);
    }

    [Fact]
    public async Task MissingAndEmptyConditionsBehaveLikeOrdinaryAttempts()
    {
        using var fixture = new Fixture();
        Assert.True(await fixture.Guard.AttemptWhenAsync(fixture.Provider, Credentials()));
        Assert.True(await fixture.Guard.AttemptWhenAllAsync(fixture.Provider, Credentials(), Array.Empty<Func<ClaimsPrincipal, AuthenticationGuard, bool>>()));
        Assert.Equal(2, fixture.Provider.Rehashes);
        Assert.Equal(2, fixture.Authentication.SignIns);
    }

    [Fact]
    public async Task RejectedConditionsPreserveTheExistingPrincipalAndCredentialSnapshot()
    {
        using var fixture = new Fixture();
        var previous = Principal("previous");
        await fixture.Guard.LoginAsync(previous);
        fixture.Observed.Clear();
        var credentials = Credentials();
        IReadOnlyDictionary<string, object?>? failed = null;
        fixture.Events.Listen<AuthenticationFailed>(message => { failed = message.Credentials; });
        Assert.False(await fixture.Guard.AttemptWhenAsync(fixture.Provider, credentials, (_, _) =>
        { credentials["password"] = "mutated"; return false; }));
        Assert.Same(previous, fixture.Context.User);
        Assert.Same(previous, await fixture.Guard.UserAsync());
        Assert.Equal("correct", failed!["password"]);
        Assert.Equal(1, fixture.Authentication.SignIns);
    }

    [Fact]
    public async Task PredicateExceptionsPropagateWithoutRehashLoginOrFailedNotification()
    {
        using var fixture = new Fixture();
        await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Guard.AttemptWhenAsync(fixture.Provider, Credentials(),
            (Func<ClaimsPrincipal, AuthenticationGuard, bool>)((_, _) => throw new InvalidOperationException("policy failed"))));
        Assert.Equal(new[] { "attempting", "verify", "validated" }, fixture.Observed);
        Assert.Equal(0, fixture.Provider.Rehashes);
        Assert.Equal(0, fixture.Authentication.SignIns);
    }

    [Fact]
    public async Task CancellationDuringPredicatePreventsRehashAndSignIn()
    {
        using var fixture = new Fixture();
        using var cancelled = new CancellationTokenSource();
        await Assert.ThrowsAsync<OperationCanceledException>(() => fixture.Guard.AttemptWhenAsync(fixture.Provider, Credentials(),
            async (_, _, token) => { await Task.Yield(); cancelled.Cancel(); token.ThrowIfCancellationRequested(); return true; },
            cancellationToken: cancelled.Token));
        Assert.Equal(0, fixture.Provider.Rehashes);
        Assert.Equal(0, fixture.Authentication.SignIns);
        Assert.DoesNotContain("failed", fixture.Observed);
    }

    [Fact]
    public async Task AcceptedConditionStillHonorsDisabledPasswordRehashing()
    {
        using var fixture = new Fixture();
        fixture.Guard.RehashOnLogin = false;
        Assert.True(await fixture.Guard.AttemptWhenAsync(fixture.Provider, Credentials(), (_, _) => true));
        Assert.Equal(0, fixture.Provider.Rehashes);
        Assert.Equal(1, fixture.Authentication.SignIns);
    }

    private static ClaimsPrincipal Principal(string id) => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "web"));
    private static Dictionary<string, object?> Credentials() => new() { ["password"] = "correct" };
}
