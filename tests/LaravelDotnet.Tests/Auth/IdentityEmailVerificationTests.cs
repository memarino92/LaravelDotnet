using System.Security.Claims;
using LaravelDotnet.Auth;
using LaravelDotnet.Events;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// EmailVerificationRequest fulfillment and MustVerifyEmail semantics adapted to Identity tokens.
public sealed class IdentityEmailVerificationTests
{
    private sealed class Store : IUserPasswordStore<IdentityUser>, IUserEmailStore<IdentityUser>, IUserSecurityStampStore<IdentityUser>
    {
        public IdentityUser Other { get; } = new() { Id = "2", UserName = "other", NormalizedUserName = "OTHER", Email = "other@example.test", SecurityStamp = "original" };
        public IdentityUser User { get; } = new() { Id = "1", UserName = "owner", NormalizedUserName = "OWNER", Email = "owner@example.test", NormalizedEmail = "OWNER@EXAMPLE.TEST", PasswordHash = "old", SecurityStamp = "original" };
        public int Updates { get; private set; }
        public int HashSets { get; private set; }
        public bool FailUpdate { get; set; }
        public void Dispose() { }
        public Task<IdentityUser?> FindByIdAsync(string id, CancellationToken token) => Task.FromResult(id == User.Id ? User : id == Other.Id ? Other : null);
        public Task<IdentityUser?> FindByNameAsync(string name, CancellationToken token) => Task.FromResult(name == User.NormalizedUserName ? User : name == Other.NormalizedUserName ? Other : null);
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
    private sealed class Fixture : IDisposable
    {
        private readonly ServiceProvider services;
        public Store Store { get; }
        public UserManager<IdentityUser> Manager { get; }
        public IdentityEmailVerification<IdentityUser> Verification { get; }
        public int VerifiedEvents { get; private set; }
        public string? Token { get; private set; }
        public int Deliveries { get; private set; }
        public Fixture()
        {
            var collection = new ServiceCollection(); collection.AddLogging(); collection.AddDataProtection().UseEphemeralDataProtectionProvider();
            collection.AddIdentityCore<IdentityUser>().AddDefaultTokenProviders().AddUserStore<Store>();
            services = collection.BuildServiceProvider(); Store = (Store)services.GetRequiredService<IUserStore<IdentityUser>>();
            Manager = services.GetRequiredService<UserManager<IdentityUser>>(); var events = new EventDispatcher();
            events.Listen<EmailVerified<IdentityUser>>(message => { Assert.Same(Store.User, message.User); Assert.True(message.User.EmailConfirmed); VerifiedEvents++; });
            Verification = new(Manager, events);
        }
        public Task Deliver(IdentityUser user, string token, CancellationToken cancellationToken)
        { Assert.Same(Store.User, user); Deliveries++; Token = token; return Task.CompletedTask; }
        public void Dispose() => services.Dispose();
    }
    private static ClaimsPrincipal Principal(string id = "1", bool authenticated = true) =>
        new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], authenticated ? "web" : null));
    [Fact]
    public async Task DeliveryAndVerificationUseIdentityTokensAndEmitVerifiedOnce()
    {
        using var fixture = new Fixture(); var principal = Principal();
        Assert.True((await fixture.Verification.SendVerificationAsync(principal, fixture.Deliver)).Succeeded);
        Assert.NotNull(fixture.Token); Assert.False(fixture.Store.User.EmailConfirmed); Assert.Equal(0, fixture.VerifiedEvents);
        Assert.True((await fixture.Verification.VerifyAsync(principal, fixture.Token)).Succeeded);
        Assert.True(await fixture.Manager.IsEmailConfirmedAsync(fixture.Store.User)); Assert.Equal(1, fixture.VerifiedEvents);
        Assert.True((await fixture.Verification.VerifyAsync(principal, fixture.Token)).Succeeded); Assert.Equal(1, fixture.VerifiedEvents);
    }
    [Fact]
    public async Task AlreadyVerifiedUsersDoNotReceiveAnotherNotification()
    {
        using var fixture = new Fixture(); fixture.Store.User.EmailConfirmed = true;
        Assert.True((await fixture.Verification.SendVerificationAsync(Principal(), fixture.Deliver)).Succeeded);
        Assert.Equal(0, fixture.Deliveries); Assert.Equal(0, fixture.VerifiedEvents);
    }
    [Theory]
    [InlineData("", true)]
    [InlineData("missing", true)]
    [InlineData("1", false)]
    public async Task MissingAndGuestUsersAreRejectedWithoutDelivery(string id, bool authenticated)
    {
        using var fixture = new Fixture(); var principal = Principal(id, authenticated);
        var sent = await fixture.Verification.SendVerificationAsync(principal, fixture.Deliver);
        Assert.False(sent.Succeeded); Assert.Equal("InvalidUser", Assert.Single(sent.Errors).Code);
        Assert.False((await fixture.Verification.VerifyAsync(principal, "token")).Succeeded);
        Assert.Equal(0, fixture.Deliveries); Assert.Equal(0, fixture.VerifiedEvents);
    }
    [Fact]
    public async Task IncorrectTokenDoesNotConfirmOrEmitEvent()
    {
        using var fixture = new Fixture(); var result = await fixture.Verification.VerifyAsync(Principal(), "invalid");
        Assert.False(result.Succeeded); Assert.False(fixture.Store.User.EmailConfirmed); Assert.Equal(0, fixture.VerifiedEvents);
    }
    [Fact]
    public async Task TokenCannotConfirmDifferentAuthenticatedUser()
    {
        using var fixture = new Fixture(); await fixture.Verification.SendVerificationAsync(Principal(), fixture.Deliver);
        Assert.False((await fixture.Verification.VerifyAsync(Principal("2"), fixture.Token!)).Succeeded);
        Assert.False(fixture.Store.Other.EmailConfirmed); Assert.False(fixture.Store.User.EmailConfirmed); Assert.Equal(0, fixture.VerifiedEvents);
    }
    [Fact]
    public async Task StoreFailureReturnsIdentityErrorsWithoutVerifiedEvent()
    {
        using var fixture = new Fixture(); await fixture.Verification.SendVerificationAsync(Principal(), fixture.Deliver); fixture.Store.FailUpdate = true;
        var result = await fixture.Verification.VerifyAsync(Principal(), fixture.Token!);
        Assert.False(result.Succeeded); Assert.Equal("StoreFailure", Assert.Single(result.Errors).Code); Assert.Equal(0, fixture.VerifiedEvents);
    }
    [Fact]
    public async Task CancellationStopsBeforeDeliveryOrStateChange()
    {
        using var fixture = new Fixture(); using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Verification.SendVerificationAsync(Principal(), fixture.Deliver, cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Verification.VerifyAsync(Principal(), "token", cancellation.Token));
        Assert.Equal(0, fixture.Deliveries); Assert.False(fixture.Store.User.EmailConfirmed);
    }
    [Fact]
    public async Task DeliveryExceptionsPropagateWithoutConfirmingEmail()
    {
        using var fixture = new Fixture();
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => fixture.Verification.SendVerificationAsync(Principal(), (_, _, _) => throw new InvalidOperationException("delivery")));
        Assert.Equal("delivery", error.Message); Assert.False(fixture.Store.User.EmailConfirmed); Assert.Equal(0, fixture.VerifiedEvents);
    }
}
