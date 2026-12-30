using System.Data.Common;
using System.Security.Claims;
using LaravelDotnet.Auth;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Events;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// AuthEloquentUserProviderTest::testRehashPasswordIfRequired/testDontRehashPasswordIfNotRequired
// and SessionGuard attempt/validate/rehashOnLogin lifecycle contracts.
public sealed class PasswordRehashingTests
{
    private sealed class User : Model
    {
        protected override IReadOnlyCollection<string> Fillable => ["email"];
        protected override IReadOnlyCollection<string> Hidden => ["password", "secret_hash"];
        protected override DateTimeOffset FreshTimestamp() => new(2026, 3, 26, 0, 0, 0, TimeSpan.Zero);
    }
    private sealed class Hasher : IPasswordHasher<User>
    {
        public PasswordVerificationResult Result { get; set; } = PasswordVerificationResult.SuccessRehashNeeded;
        public int HashCalls { get; private set; }
        public Action? OnHash { get; set; }
        public string HashPassword(User user, string password)
        {
            HashCalls++;
            OnHash?.Invoke();
            Assert.Equal("correct", password);
            return "new-hash-" + HashCalls;
        }
        public PasswordVerificationResult VerifyHashedPassword(User user, string hashedPassword, string providedPassword) =>
            providedPassword != "correct" ? PasswordVerificationResult.Failed :
                hashedPassword.StartsWith("new-hash-", StringComparison.Ordinal) ? PasswordVerificationResult.Success : Result;
    }
    private sealed class AuthenticationService(List<string>? observed = null) : IAuthenticationService
    {
        public ClaimsPrincipal? User { get; set; }
        public int SignIns { get; private set; }
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
            Task.FromResult(User is null ? AuthenticateResult.NoResult() : AuthenticateResult.Success(new AuthenticationTicket(User, scheme ?? "web")));
        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
        { observed?.Add("handler"); SignIns++; User = principal; return Task.CompletedTask; }
        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
    }

    [Fact]
    public async Task IdentityRehashUpgradePreservesPasswordAndUpdatesStoredHash()
    {
        using var db = OpenDatabase();
        var oldHasher = new PasswordHasher<User>(Options.Create(new PasswordHasherOptions { IterationCount = 10_000 }));
        var currentHasher = new PasswordHasher<User>(Options.Create(new PasswordHasherOptions { IterationCount = 20_000 }));
        var user = Model.Find<User>(db, 1)!;
        var oldHash = oldHasher.HashPassword(user, "correct");
        new SqliteQueryBuilder("users").Where("id", 1).Update(db, new Dictionary<string, object?> { ["password"] = oldHash });
        var provider = Provider(db, currentHasher);
        var validation = (await provider.ValidateCredentialsAsync(Credentials()))!;
        Assert.Equal(oldHash, Stored(db)); // Validation alone has no write.
        await validation.RehashPasswordIfRequiredAsync();
        var hash = Stored(db);
        Assert.NotEqual(oldHash, hash);
        Assert.Equal(PasswordVerificationResult.Success, currentHasher.VerifyHashedPassword(user, hash, "correct"));
        Assert.Equal(PasswordVerificationResult.Failed, currentHasher.VerifyHashedPassword(user, hash, "wrong"));
    }

    [Fact]
    public async Task GuardOrdersValidationRehashSaveAndHandlerLogin()
    {
        using var db = OpenDatabase();
        var observed = new List<string>();
        var events = new EventDispatcher();
        events.Listen<AuthenticationAttempting>(_ => { observed.Add("attempting"); });
        events.Listen<AuthenticationValidated>(_ => { observed.Add("validated"); });
        events.Listen<AuthenticationLogin>(_ => { observed.Add("login"); });
        events.Listen("eloquent.saving: " + typeof(User).FullName, _ => { observed.Add("saving"); });
        events.Listen("eloquent.saved: " + typeof(User).FullName, _ => { observed.Add("saved"); });
        var hasher = new Hasher { OnHash = () => observed.Add("hash") };
        var provider = Provider(db, hasher); provider.EventDispatcher = events;
        var authentication = new AuthenticationService(observed);
        using var services = Services(authentication);
        var guard = new AuthenticationGuard(new DefaultHttpContext { RequestServices = services }, "web", events);
        Assert.True(await guard.AttemptAsync(provider, Credentials()));
        Assert.Equal(new[] { "attempting", "validated", "hash", "saving", "saved", "handler", "login" }, observed);
        Assert.Equal("new-hash-1", Stored(db));
        Assert.Equal("2026-03-26 00:00:00", Model.Find<User>(db, 1)!["updated_at"]);
        Assert.Equal("Unchanged", Model.Find<User>(db, 1)!["name"]);
    }

    [Fact]
    public async Task ValidationAndDirectProviderAuthenticationDoNotRehash()
    {
        using var db = OpenDatabase();
        var hasher = new Hasher();
        var provider = Provider(db, hasher);
        var authentication = new AuthenticationService();
        using var services = Services(authentication);
        var guard = new AuthenticationGuard(new DefaultHttpContext { RequestServices = services }, "web");
        Assert.NotNull(await provider.AuthenticateAsync(Credentials()));
        Assert.True(await guard.ValidateAsync(provider, Credentials()));
        Assert.Equal(0, hasher.HashCalls);
        Assert.Equal("old-hash", Stored(db));
        Assert.Equal(0, authentication.SignIns);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task RehashRunsOnlyWhenEnabledAndRequired(bool enabled, bool required)
    {
        using var db = OpenDatabase();
        var hasher = new Hasher { Result = required ? PasswordVerificationResult.SuccessRehashNeeded : PasswordVerificationResult.Success };
        var authentication = new AuthenticationService();
        using var services = Services(authentication);
        var guard = new AuthenticationGuard(new DefaultHttpContext { RequestServices = services }, "web") { RehashOnLogin = enabled };
        Assert.True(await guard.AttemptAsync(Provider(db, hasher), Credentials()));
        Assert.Equal(enabled && required ? 1 : 0, hasher.HashCalls);
        Assert.Equal(1, authentication.SignIns);
    }

    [Fact]
    public async Task BoundRehashCanBeForcedAndOrdinaryRepeatedCallsDoNotRewrite()
    {
        using var db = OpenDatabase();
        var hasher = new Hasher { Result = PasswordVerificationResult.Success };
        var validation = (await Provider(db, hasher).ValidateCredentialsAsync(Credentials()))!;
        await validation.RehashPasswordIfRequiredAsync();
        Assert.Equal(0, hasher.HashCalls);
        await validation.RehashPasswordIfRequiredAsync(force: true);
        await validation.RehashPasswordIfRequiredAsync();
        Assert.Equal(1, hasher.HashCalls);
        Assert.Equal("new-hash-1", Stored(db));
        await validation.RehashPasswordIfRequiredAsync(force: true);
        Assert.Equal(2, hasher.HashCalls);
    }

    [Fact]
    public async Task CustomPasswordColumnAndCallerTransactionApplyToLookupAndSave()
    {
        using var db = OpenDatabase();
        using (var transaction = db.BeginTransaction())
        {
            var provider = Provider(db, new Hasher(), "secret_hash", transaction);
            var validation = (await provider.ValidateCredentialsAsync(Credentials()))!;
            await validation.RehashPasswordIfRequiredAsync();
            Assert.Equal("new-hash-1", Stored(db, "secret_hash", transaction));
            Assert.Equal("old-hash", Stored(db, transaction: transaction));
            transaction.Rollback();
        }
        Assert.Equal("old-secret", Stored(db, "secret_hash"));
        Assert.Equal("2020-01-01 00:00:00", Model.Find<User>(db, 1)!["updated_at"]);
    }

    [Fact]
    public async Task WrongCredentialsNeverHashOrWrite()
    {
        using var db = OpenDatabase();
        var hasher = new Hasher();
        var provider = Provider(db, hasher);
        var credentials = Credentials(); credentials["password"] = "wrong";
        Assert.Null(await provider.ValidateCredentialsAsync(credentials));
        Assert.Equal(0, hasher.HashCalls);
        Assert.Equal("old-hash", Stored(db));
    }

    [Fact]
    public async Task RehashWriteFailurePreventsLoginAndPreservesCurrentPrincipal()
    {
        using var db = OpenDatabase();
        using var command = db.CreateCommand();
        command.CommandText = "CREATE TRIGGER reject_rehash BEFORE UPDATE OF password ON users BEGIN SELECT RAISE(ABORT,'write failed'); END";
        command.ExecuteNonQuery();
        var authentication = new AuthenticationService();
        var previous = Principal("existing"); authentication.User = previous;
        using var services = Services(authentication);
        var context = new DefaultHttpContext { RequestServices = services, User = previous };
        var guard = new AuthenticationGuard(context, "web");
        await Assert.ThrowsAsync<SqliteException>(() => guard.AttemptAsync(Provider(db, new Hasher()), Credentials()));
        Assert.Equal(0, authentication.SignIns);
        Assert.Same(previous, context.User);
        Assert.Same(previous, await guard.UserAsync());
        Assert.Equal("old-hash", Stored(db));
    }

    [Fact]
    public async Task CancellationDuringHashGenerationPreventsWriteAndLogin()
    {
        using var db = OpenDatabase();
        using var cancelled = new CancellationTokenSource();
        var hasher = new Hasher { OnHash = cancelled.Cancel };
        var authentication = new AuthenticationService();
        using var services = Services(authentication);
        var guard = new AuthenticationGuard(new DefaultHttpContext { RequestServices = services }, "web");
        await Assert.ThrowsAsync<OperationCanceledException>(() => guard.AttemptAsync(Provider(db, hasher), Credentials(), cancellationToken: cancelled.Token));
        Assert.Equal("old-hash", Stored(db));
        Assert.Equal(0, authentication.SignIns);
    }

    [Fact]
    public async Task ModelEventCancellationRetainsLaravelsSuccessfulLoginBehavior()
    {
        using var db = OpenDatabase();
        var events = new EventDispatcher();
        events.Listen("eloquent.saving: " + typeof(User).FullName, _ => false);
        var provider = Provider(db, new Hasher()); provider.EventDispatcher = events;
        var authentication = new AuthenticationService();
        using var services = Services(authentication);
        var guard = new AuthenticationGuard(new DefaultHttpContext { RequestServices = services }, "web");
        Assert.True(await guard.AttemptAsync(provider, Credentials()));
        Assert.Equal("old-hash", Stored(db));
        Assert.Equal(1, authentication.SignIns);
    }

    [Fact]
    public async Task HashGenerationFailureDoesNotWriteOrSignIn()
    {
        using var db = OpenDatabase();
        var hasher = new Hasher { OnHash = () => throw new InvalidOperationException("hash failed") };
        var authentication = new AuthenticationService();
        using var services = Services(authentication);
        var guard = new AuthenticationGuard(new DefaultHttpContext { RequestServices = services }, "web");
        await Assert.ThrowsAsync<InvalidOperationException>(() => guard.AttemptAsync(Provider(db, hasher), Credentials()));
        Assert.Equal("old-hash", Stored(db));
        Assert.Equal(0, authentication.SignIns);
    }

    [Fact]
    public async Task MalformedStoredHashDoesNotProduceAValidatedResult()
    {
        using var db = OpenDatabase();
        var provider = Provider(db, new PasswordHasher<User>());
        Assert.Null(await provider.ValidateCredentialsAsync(Credentials()));
        Assert.Equal("old-hash", Stored(db));
    }

    [Fact]
    public async Task CancellationAfterValidationStillPreventsLoginWhenRehashIsDisabled()
    {
        using var db = OpenDatabase();
        using var cancelled = new CancellationTokenSource();
        var events = new EventDispatcher();
        events.Listen<AuthenticationValidated>(_ => cancelled.Cancel());
        var hasher = new Hasher();
        var authentication = new AuthenticationService();
        using var services = Services(authentication);
        var guard = new AuthenticationGuard(new DefaultHttpContext { RequestServices = services }, "web", events) { RehashOnLogin = false };
        await Assert.ThrowsAsync<OperationCanceledException>(() => guard.AttemptAsync(Provider(db, hasher), Credentials(), cancellationToken: cancelled.Token));
        Assert.Equal(0, hasher.HashCalls);
        Assert.Equal(0, authentication.SignIns);
    }

    private static EloquentCredentialProvider<User> Provider(DbConnection db, IPasswordHasher<User> hasher,
        string column = "password", DbTransaction? transaction = null) => new(db, hasher, model => Principal(model.GetKey()!.ToString()!), column, transaction);
    private static ClaimsPrincipal Principal(string id) => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "web"));
    private static ServiceProvider Services(AuthenticationService authentication) => new ServiceCollection().AddSingleton<IAuthenticationService>(authentication).BuildServiceProvider();
    private static Dictionary<string, object?> Credentials() => new() { ["email"] = "taylor@example.com", ["password"] = "correct" };
    private static string Stored(DbConnection db, string column = "password", DbTransaction? transaction = null) =>
        (string)new SqliteQueryBuilder("users").Where("id", 1).First(db, transaction: transaction)![column]!;
    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE users (id INTEGER PRIMARY KEY, email TEXT, name TEXT, password TEXT, secret_hash TEXT, created_at TEXT, updated_at TEXT);
            INSERT INTO users VALUES (1,'taylor@example.com','Unchanged','old-hash','old-secret','2020-01-01 00:00:00','2020-01-01 00:00:00');
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
