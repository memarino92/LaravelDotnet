using System.Security.Claims;
using LaravelDotnet.Auth;
using LaravelDotnet.Events;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// SessionGuard::validate delegates to hasValidCredentials, including its validated event.
public sealed class CredentialValidationEventTests
{
    private sealed class Provider(Func<CancellationToken, CredentialValidationResult?> validate) : ICredentialProvider
    {
        public Task<ClaimsPrincipal?> AuthenticateAsync(IReadOnlyDictionary<string, object?> credentials, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Use validation capability");
        public Task<CredentialValidationResult?> ValidateCredentialsAsync(IReadOnlyDictionary<string, object?> credentials, CancellationToken cancellationToken = default) =>
            Task.FromResult(validate(cancellationToken));
    }
    private static ClaimsPrincipal Principal(string name) => new(new ClaimsIdentity([new Claim(ClaimTypes.Name, name)], "web"));
    private static readonly IReadOnlyDictionary<string, object?> Credentials = new Dictionary<string, object?> { ["password"] = "plain" };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ValidationEmitsOnlySuccessfulValidatedEventAndPreservesCurrentUser(bool valid)
    {
        var previous = Principal("previous"); var candidate = Principal("candidate");
        var context = new DefaultHttpContext(); var events = new EventDispatcher();
        var guard = new AuthenticationGuard(context, "web", events); guard.SetUser(previous);
        var observed = new List<string>(); var rehashes = 0;
        events.Listen<AuthenticationAttempting>(_ => { observed.Add("attempting"); });
        events.Listen<AuthenticationFailed>(_ => { observed.Add("failed"); });
        events.Listen<AuthenticationLogin>(_ => { observed.Add("login"); });
        events.Listen<AuthenticationAuthenticated>(_ => { observed.Add("authenticated"); });
        events.Listen<AuthenticationValidated>(message =>
        {
            Assert.Equal("web", message.Scheme); Assert.Same(candidate, message.User);
            Assert.Same(previous, context.User); observed.Add("validated");
        });
        var provider = new Provider(_ => valid ? new CredentialValidationResult(candidate, (_, _) => { rehashes++; return Task.CompletedTask; }) : null);
        Assert.Equal(valid, await guard.ValidateAsync(provider, Credentials));
        Assert.Equal(valid ? new[] { "validated" } : Array.Empty<string>(), observed);
        Assert.Same(previous, context.User); Assert.Same(previous, await guard.UserAsync());
        Assert.Equal(0, rehashes);
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CancellationByProviderStopsBeforeEventEvenWhenProviderIgnoresToken(bool valid)
    {
        using var cancellation = new CancellationTokenSource(); var count = 0;
        var events = new EventDispatcher(); events.Listen<AuthenticationValidated>(_ => { count++; });
        var guard = new AuthenticationGuard(new DefaultHttpContext(), events: events);
        var provider = new Provider(_ => { cancellation.Cancel(); return valid ? new CredentialValidationResult(Principal("candidate")) : null; });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => guard.ValidateAsync(provider, Credentials, cancellation.Token));
        Assert.Equal(0, count);
    }
    [Fact]
    public async Task ValidatedListenerCancellationPropagatesWithoutRehashing()
    {
        using var cancellation = new CancellationTokenSource(); var rehashes = 0;
        var events = new EventDispatcher(); events.Listen<AuthenticationValidated>(_ => cancellation.Cancel());
        var context = new DefaultHttpContext(); var previous = context.User;
        var guard = new AuthenticationGuard(context, events: events);
        var provider = new Provider(_ => new CredentialValidationResult(Principal("candidate"), (_, _) => { rehashes++; return Task.CompletedTask; }));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => guard.ValidateAsync(provider, Credentials, cancellation.Token));
        Assert.Same(previous, context.User); Assert.Equal(0, rehashes);
    }
    [Fact]
    public async Task ProviderErrorsPropagateWithoutValidatedEvent()
    {
        var events = new EventDispatcher(); var count = 0;
        events.Listen<AuthenticationValidated>(_ => { count++; });
        var guard = new AuthenticationGuard(new DefaultHttpContext(), events: events);
        var provider = new Provider(_ => throw new InvalidOperationException("lookup failed"));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => guard.ValidateAsync(provider, Credentials));
        Assert.Equal("lookup failed", error.Message); Assert.Equal(0, count);
    }
}
