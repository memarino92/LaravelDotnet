using System.Security.Claims;
using LaravelDotnet.Auth;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// Adapt the provider validation/identifier/rehash contracts to established Identity stores.
public sealed class IdentityCredentialProviderTests
{
    [Theory]
    [InlineData(PasswordVerificationResult.Success, true)]
    [InlineData(PasswordVerificationResult.SuccessRehashNeeded, true)]
    [InlineData(PasswordVerificationResult.Failed, false)]
    public async Task CurrentPasswordVerificationUsesPrincipalIdWithoutUpdatingHashOrStamp(PasswordVerificationResult result, bool valid)
    {
        using var fixture = new Fixture(loginKey: "unused-login-field"); fixture.Hasher.Result = result;
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "1")], "current"));
        Assert.Equal(valid, await fixture.Provider.VerifyPasswordAsync(principal, "correct"));
        Assert.Equal(1, fixture.Hasher.Verifications); Assert.Equal(0, fixture.Hasher.Hashes); Assert.Equal(0, fixture.Store.HashSets); Assert.Equal(0, fixture.Store.Updates);
        Assert.Equal("old", fixture.Store.User.PasswordHash); Assert.Equal("original", fixture.Store.User.SecurityStamp);
        Assert.False(await fixture.Provider.VerifyPasswordAsync(new ClaimsPrincipal(new ClaimsIdentity()), "correct"));
        Assert.Equal(1, fixture.Hasher.Verifications);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Provider.VerifyPasswordAsync(principal, "correct", cancellation.Token));
        Assert.Equal(1, fixture.Hasher.Verifications);
    }

    private sealed class Store : IUserPasswordStore<IdentityUser>, IUserEmailStore<IdentityUser>, IUserSecurityStampStore<IdentityUser>
    {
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
    private sealed class Hasher : IPasswordHasher<IdentityUser>
    {
        public int Hashes { get; private set; }
        public int Verifications { get; private set; }
        public PasswordVerificationResult Result { get; set; } = PasswordVerificationResult.SuccessRehashNeeded;
        public string HashPassword(IdentityUser user, string password) { Hashes++; Assert.Equal("correct", password); return "new"; }
        public PasswordVerificationResult VerifyHashedPassword(IdentityUser user, string hash, string password)
        { Verifications++; return password == "correct" ? Result : PasswordVerificationResult.Failed; }
    }
    private sealed class Fixture : IDisposable
    {
        private readonly ServiceProvider services;
        public Store Store { get; }
        public Hasher Hasher { get; } = new();
        public UserManager<IdentityUser> Manager { get; }
        public IdentityCredentialProvider<IdentityUser> Provider { get; }
        public Fixture(string loginKey = "email", bool useEmail = true)
        {
            var collection = new ServiceCollection(); collection.AddLogging(); collection.AddIdentityCore<IdentityUser>().AddUserStore<Store>();
            services = collection.BuildServiceProvider(); Store = (Store)services.GetRequiredService<IUserStore<IdentityUser>>();
            Manager = services.GetRequiredService<UserManager<IdentityUser>>(); Manager.PasswordHasher = Hasher;
            Provider = new(Manager, services.GetRequiredService<IUserClaimsPrincipalFactory<IdentityUser>>(), Store, loginKey, useEmail);
        }
        public void Dispose() => services.Dispose();
    }
    private static Dictionary<string, object?> Credentials(string password = "correct") => new() { ["email"] = "owner@example.test", ["password"] = password };
    [Fact]
    public async Task ValidationDoesNotUpgradeButRequestLoginRefreshesRotatedStampClaims()
    {
        using var fixture = new Fixture(); var context = new DefaultHttpContext(); var guard = new AuthenticationGuard(context);
        Assert.True(await guard.ValidateAsync(fixture.Provider, Credentials())); Assert.Equal(0, fixture.Store.Updates); Assert.Equal(0, fixture.Hasher.Hashes);
        Assert.True(await guard.OnceAsync(fixture.Provider, Credentials())); Assert.Equal(1, fixture.Store.Updates); Assert.Equal(1, fixture.Store.HashSets);
        Assert.Equal("new", fixture.Store.User.PasswordHash); Assert.NotEqual("original", fixture.Store.User.SecurityStamp);
        Assert.Equal(fixture.Store.User.SecurityStamp, context.User.FindFirst(fixture.Manager.Options.ClaimsIdentity.SecurityStampClaimType)!.Value);
        Assert.Equal("1", await guard.IdAsync());
    }
    [Fact]
    public async Task RehashDisabledPreservesHashAndStamp()
    {
        using var fixture = new Fixture(); var guard = new AuthenticationGuard(new DefaultHttpContext()) { RehashOnLogin = false };
        Assert.True(await guard.OnceAsync(fixture.Provider, Credentials())); Assert.Equal(0, fixture.Store.Updates);
        Assert.Equal("old", fixture.Store.User.PasswordHash); Assert.Equal("original", fixture.Store.User.SecurityStamp);
    }
    [Fact]
    public async Task ForcedRehashWorksForCurrentHashAndOrdinaryRepeatDoesNotWrite()
    {
        using var fixture = new Fixture(); fixture.Hasher.Result = PasswordVerificationResult.Success;
        var result = (await fixture.Provider.ValidateCredentialsAsync(Credentials()))!;
        await result.RehashPasswordIfRequiredAsync(); Assert.Equal(0, fixture.Store.Updates);
        await result.RehashPasswordIfRequiredAsync(force: true); await result.RehashPasswordIfRequiredAsync();
        Assert.Equal(1, fixture.Store.Updates); Assert.Equal(1, fixture.Hasher.Hashes);
    }
    [Fact]
    public async Task AdditionalCredentialsFailClosedUnlessExplicitlyChecked()
    {
        using var fixture = new Fixture(); var credentials = Credentials(); credentials["tenant"] = 42;
        Assert.Null(await fixture.Provider.AuthenticateAsync(credentials)); Assert.Equal(0, fixture.Hasher.Verifications);
        fixture.Provider.AdditionalCredentials = (user, extra, _) => Task.FromResult(user.Id == "1" && extra["tenant"] is 42);
        Assert.NotNull(await fixture.Provider.AuthenticateAsync(credentials)); credentials["tenant"] = 99;
        Assert.Null(await fixture.Provider.AuthenticateAsync(credentials)); Assert.Equal(1, fixture.Hasher.Verifications);
    }
    [Fact]
    public async Task UsernameAndIdentifierLookupsUseConfiguredIdentityStore()
    {
        using var fixture = new Fixture("login", useEmail: false);
        Assert.NotNull(await fixture.Provider.AuthenticateAsync(new Dictionary<string, object?> { ["login"] = "owner", ["password"] = "correct" }));
        Assert.NotNull(await fixture.Provider.RetrieveByIdAsync(1)); Assert.Null(await fixture.Provider.RetrieveByIdAsync("missing"));
        Assert.Equal(1, fixture.Hasher.Verifications); Assert.Equal(0, fixture.Hasher.Hashes);
    }
    [Theory]
    [InlineData("wrong")]
    [InlineData("")]
    public async Task InvalidPasswordsDoNotCreateSuccessfulResultOrUpgrade(string password)
    {
        using var fixture = new Fixture(); Assert.Null(await fixture.Provider.ValidateCredentialsAsync(Credentials(password)));
        Assert.Equal(0, fixture.Store.Updates); Assert.Equal(0, fixture.Hasher.Hashes);
    }
    [Fact]
    public async Task MissingLoginPasswordUserOrStoredHashDoesNotVerify()
    {
        using var fixture = new Fixture();
        Assert.Null(await fixture.Provider.AuthenticateAsync(new Dictionary<string, object?> { ["email"] = "owner@example.test" }));
        Assert.Null(await fixture.Provider.AuthenticateAsync(new Dictionary<string, object?> { ["password"] = "correct" }));
        var missing = Credentials(); missing["email"] = "missing@example.test";
        Assert.Null(await fixture.Provider.AuthenticateAsync(missing));
        fixture.Store.User.PasswordHash = null;
        Assert.Null(await fixture.Provider.AuthenticateAsync(Credentials())); Assert.Equal(0, fixture.Hasher.Verifications);
    }

    [Fact]
    public async Task FailedStoreUpdateStopsBeforeReplacingRequestUser()
    {
        using var fixture = new Fixture(); fixture.Store.FailUpdate = true;
        var previous = new ClaimsPrincipal(new ClaimsIdentity([], "previous")); var context = new DefaultHttpContext(); var guard = new AuthenticationGuard(context); guard.SetUser(previous);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => guard.OnceAsync(fixture.Provider, Credentials()));
        Assert.Contains("StoreFailure", error.Message); Assert.Same(previous, context.User);
    }
    [Fact]
    public async Task AdditionalConditionCancellationStopsBeforePasswordVerification()
    {
        using var fixture = new Fixture(); using var cancellation = new CancellationTokenSource();
        fixture.Provider.AdditionalCredentials = (_, _, _) => { cancellation.Cancel(); return Task.FromResult(true); };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Provider.AuthenticateAsync(Credentials(), cancellation.Token));
        Assert.Equal(0, fixture.Hasher.Verifications); Assert.Equal(0, fixture.Store.Updates);
    }
}
