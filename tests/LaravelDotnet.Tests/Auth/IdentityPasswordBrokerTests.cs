using LaravelDotnet.Auth;
using LaravelDotnet.Events;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// AuthPasswordBrokerTest invalid-user, throttle, delivery callback, invalid-token and reset cases.
public sealed class IdentityPasswordBrokerTests
{
    private sealed class Store : IUserPasswordStore<IdentityUser>, IUserEmailStore<IdentityUser>, IUserSecurityStampStore<IdentityUser>, IUserAuthenticationTokenStore<IdentityUser>
    {
        public Dictionary<(string Provider, string Name), string?> Tokens { get; } = new();
        public Task SetTokenAsync(IdentityUser user, string provider, string name, string? value, CancellationToken token)
        { Tokens[(provider, name)] = value; return Task.CompletedTask; }
        public Task RemoveTokenAsync(IdentityUser user, string provider, string name, CancellationToken token)
        { Tokens.Remove((provider, name)); return Task.CompletedTask; }
        public Task<string?> GetTokenAsync(IdentityUser user, string provider, string name, CancellationToken token) => Task.FromResult(Tokens.GetValueOrDefault((provider, name)));
        public IdentityUser User { get; } = new() { Id = "1", UserName = "owner", NormalizedUserName = "OWNER", Email = "owner@example.test", NormalizedEmail = "OWNER@EXAMPLE.TEST", PasswordHash = "old", SecurityStamp = "original" };
        public int Updates { get; private set; }
        public int HashSets { get; private set; }
        public bool FailUpdate { get; set; }
        public void Dispose() { }
        public Task<IdentityUser?> FindByIdAsync(string id, CancellationToken token) => Task.FromResult(id == User.Id ? User : null);
        public Task<IdentityUser?> FindByNameAsync(string name, CancellationToken token) => Task.FromResult(name == User.NormalizedUserName ? User : null);
        public Task<IdentityUser?> FindByEmailAsync(string email, CancellationToken token) => Task.FromResult(email == User.NormalizedEmail ? User : null);
        public Task<string> GetUserIdAsync(IdentityUser user, CancellationToken token) => Task.FromResult(user.Id);
        public Task<string?> GetUserNameAsync(IdentityUser user, CancellationToken token) => Task.FromResult(user.UserName);
        public Task SetUserNameAsync(IdentityUser user, string? name, CancellationToken token) { user.UserName = name; return Task.CompletedTask; }
        public Task<string?> GetNormalizedUserNameAsync(IdentityUser user, CancellationToken token) => Task.FromResult(user.NormalizedUserName);
        public Task SetNormalizedUserNameAsync(IdentityUser user, string? name, CancellationToken token) { user.NormalizedUserName = name; return Task.CompletedTask; }
        public Task<string?> GetPasswordHashAsync(IdentityUser user, CancellationToken token) => Task.FromResult(user.PasswordHash);
        public Task SetPasswordHashAsync(IdentityUser user, string? hash, CancellationToken token) { HashSets++; user.PasswordHash = hash; return Task.CompletedTask; }
        public Task<bool> HasPasswordAsync(IdentityUser user, CancellationToken token) => Task.FromResult(user.PasswordHash is not null);
        public Task<string?> GetEmailAsync(IdentityUser user, CancellationToken token) => Task.FromResult(user.Email);
        public Task SetEmailAsync(IdentityUser user, string? email, CancellationToken token) { user.Email = email; return Task.CompletedTask; }
        public Task<string?> GetNormalizedEmailAsync(IdentityUser user, CancellationToken token) => Task.FromResult(user.NormalizedEmail);
        public Task SetNormalizedEmailAsync(IdentityUser user, string? email, CancellationToken token) { user.NormalizedEmail = email; return Task.CompletedTask; }
        public Task<bool> GetEmailConfirmedAsync(IdentityUser user, CancellationToken token) => Task.FromResult(user.EmailConfirmed);
        public Task SetEmailConfirmedAsync(IdentityUser user, bool confirmed, CancellationToken token) { user.EmailConfirmed = confirmed; return Task.CompletedTask; }
        public Task<string?> GetSecurityStampAsync(IdentityUser user, CancellationToken token) => Task.FromResult(user.SecurityStamp);
        public Task SetSecurityStampAsync(IdentityUser user, string stamp, CancellationToken token) { user.SecurityStamp = stamp; return Task.CompletedTask; }
        public Task<IdentityResult> UpdateAsync(IdentityUser user, CancellationToken token)
        { Updates++; return Task.FromResult(FailUpdate ? IdentityResult.Failed(new IdentityError { Code = "StoreFailure" }) : IdentityResult.Success); }
        public Task<IdentityResult> CreateAsync(IdentityUser user, CancellationToken token) => throw new NotSupportedException();
        public Task<IdentityResult> DeleteAsync(IdentityUser user, CancellationToken token) => throw new NotSupportedException();
    }
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private sealed class Fixture : IDisposable
    {
        private readonly ServiceProvider services;
        public Store Store { get; }
        public Clock Clock { get; } = new();
        public EventDispatcher Events { get; } = new();
        public List<string> Observed { get; } = [];
        public UserManager<IdentityUser> Manager { get; }
        public IdentityPasswordBroker<IdentityUser> Broker { get; }
        public string? Token { get; private set; }
        public Fixture()
        {
            var collection = new ServiceCollection(); collection.AddLogging(); collection.AddDataProtection().UseEphemeralDataProtectionProvider();
            collection.AddIdentityCore<IdentityUser>().AddDefaultTokenProviders().AddUserStore<Store>();
            services = collection.BuildServiceProvider(); Store = (Store)services.GetRequiredService<IUserStore<IdentityUser>>();
            Manager = services.GetRequiredService<UserManager<IdentityUser>>();
            Store.User.PasswordHash = Manager.PasswordHasher.HashPassword(Store.User, "OldPass123!");
            Events.Listen<PasswordResetLinkSent<IdentityUser>>(message => { Assert.Same(Store.User, message.User); Observed.Add("sent"); });
            Events.Listen<PasswordReset<IdentityUser>>(message => { Assert.Same(Store.User, message.User); Observed.Add("reset"); });
            Broker = new(Manager, Clock, Events);
        }
        public Task Deliver(IdentityUser user, string token, CancellationToken cancellationToken)
        { Assert.Same(Store.User, user); Token = token; Observed.Add("delivery"); return Task.CompletedTask; }
        public void Dispose() => services.Dispose();
    }
    [Fact]
    public async Task ResetUsesIdentityTokenAndPasswordApisAndConsumesStoredToken()
    {
        using var fixture = new Fixture();
        Assert.Equal(PasswordBrokerStatus.ResetLinkSent, await fixture.Broker.SendResetLinkAsync("owner@example.test", fixture.Deliver));
        Assert.NotNull(fixture.Token); Assert.DoesNotContain(fixture.Token, Assert.Single(fixture.Store.Tokens).Value!);
        var result = await fixture.Broker.ResetAsync("owner@example.test", fixture.Token, "NewPass123!");
        Assert.Equal(PasswordBrokerStatus.PasswordReset, result.Status); Assert.Empty(result.Errors); Assert.Empty(fixture.Store.Tokens);
        Assert.True(await fixture.Manager.CheckPasswordAsync(fixture.Store.User, "NewPass123!"));
        Assert.False(await fixture.Manager.CheckPasswordAsync(fixture.Store.User, "OldPass123!"));
        Assert.NotEqual("original", fixture.Store.User.SecurityStamp);
        Assert.Equal(PasswordBrokerStatus.InvalidToken, (await fixture.Broker.ResetAsync("owner@example.test", fixture.Token, "OtherPass123!")).Status);
        Assert.Equal(new[] { "delivery", "sent", "reset" }, fixture.Observed);
    }
    [Fact]
    public async Task MissingUserDoesNotGenerateOrDeliverToken()
    {
        using var fixture = new Fixture();
        Assert.Equal(PasswordBrokerStatus.InvalidUser, await fixture.Broker.SendResetLinkAsync("missing@example.test", fixture.Deliver));
        Assert.Equal(PasswordBrokerStatus.InvalidUser, (await fixture.Broker.ResetAsync("missing@example.test", "token", "NewPass123!")).Status);
        Assert.Empty(fixture.Store.Tokens); Assert.Empty(fixture.Observed);
    }
    [Fact]
    public async Task ReissueIsThrottledUntilBoundaryThenInvalidatesPreviousLink()
    {
        using var fixture = new Fixture();
        await fixture.Broker.SendResetLinkAsync("owner@example.test", fixture.Deliver); var previous = fixture.Token!;
        Assert.Equal(PasswordBrokerStatus.ResetThrottled, await fixture.Broker.SendResetLinkAsync("owner@example.test", fixture.Deliver));
        fixture.Clock.Now += TimeSpan.FromSeconds(60);
        Assert.Equal(PasswordBrokerStatus.ResetLinkSent, await fixture.Broker.SendResetLinkAsync("owner@example.test", fixture.Deliver));
        Assert.NotEqual(previous, fixture.Token);
        Assert.Equal(PasswordBrokerStatus.InvalidToken, (await fixture.Broker.ResetAsync("owner@example.test", previous, "NewPass123!")).Status);
        Assert.Equal(PasswordBrokerStatus.PasswordReset, (await fixture.Broker.ResetAsync("owner@example.test", fixture.Token!, "NewPass123!")).Status);
    }
    [Fact]
    public async Task ExpiredOrIncorrectTokensDoNotChangePassword()
    {
        using var fixture = new Fixture(); await fixture.Broker.SendResetLinkAsync("owner@example.test", fixture.Deliver);
        Assert.Equal(PasswordBrokerStatus.InvalidToken, (await fixture.Broker.ResetAsync("owner@example.test", "wrong", "NewPass123!")).Status);
        fixture.Clock.Now += TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1);
        Assert.Equal(PasswordBrokerStatus.InvalidToken, (await fixture.Broker.ResetAsync("owner@example.test", fixture.Token!, "NewPass123!")).Status);
        Assert.True(await fixture.Manager.CheckPasswordAsync(fixture.Store.User, "OldPass123!")); Assert.DoesNotContain("reset", fixture.Observed);
    }
    [Fact]
    public async Task IdentityPasswordValidationErrorsAreReturnedWithoutConsumingLink()
    {
        using var fixture = new Fixture(); await fixture.Broker.SendResetLinkAsync("owner@example.test", fixture.Deliver);
        var invalid = await fixture.Broker.ResetAsync("owner@example.test", fixture.Token!, "x");
        Assert.Equal(PasswordBrokerStatus.ResetFailed, invalid.Status); Assert.NotEmpty(invalid.Errors); Assert.Single(fixture.Store.Tokens);
        Assert.Equal(PasswordBrokerStatus.PasswordReset, (await fixture.Broker.ResetAsync("owner@example.test", fixture.Token!, "NewPass123!")).Status);
    }
    [Fact]
    public async Task TokenMetadataIsSharedByBrokerInstancesUsingSameStore()
    {
        using var fixture = new Fixture(); await fixture.Broker.SendResetLinkAsync("owner@example.test", fixture.Deliver);
        var other = new IdentityPasswordBroker<IdentityUser>(fixture.Manager, fixture.Clock);
        Assert.Equal(PasswordBrokerStatus.ResetThrottled, await other.SendResetLinkAsync("owner@example.test", fixture.Deliver));
        Assert.Equal(PasswordBrokerStatus.PasswordReset, (await other.ResetAsync("owner@example.test", fixture.Token!, "NewPass123!")).Status);
    }
    [Fact]
    public async Task DeliveryFailurePropagatesWithoutSentEventAndRetainsThrottle()
    {
        using var fixture = new Fixture();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Broker.SendResetLinkAsync("owner@example.test", (_, _, _) => throw new InvalidOperationException("delivery failed")));
        Assert.Equal("delivery failed", error.Message); Assert.Empty(fixture.Observed);
        Assert.Equal(PasswordBrokerStatus.ResetThrottled, await fixture.Broker.SendResetLinkAsync("owner@example.test", fixture.Deliver));
    }
    [Fact]
    public async Task StoreFailurePreventsDelivery()
    {
        using var fixture = new Fixture(); fixture.Store.FailUpdate = true;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Broker.SendResetLinkAsync("owner@example.test", fixture.Deliver));
        Assert.Contains("StoreFailure", error.Message); Assert.Empty(fixture.Observed);
    }
    [Fact]
    public async Task CancellationPreventsTokenIssuanceAndDelivery()
    {
        using var fixture = new Fixture(); using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Broker.SendResetLinkAsync("owner@example.test", fixture.Deliver, cancellation.Token));
        Assert.Empty(fixture.Store.Tokens); Assert.Empty(fixture.Observed);
    }
}
