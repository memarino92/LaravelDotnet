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
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// AuthEloquentUserProviderTest::testRetrieveByIDReturnsUser and AuthGuardTest loginUsingId/onceUsingId cases.
public sealed class IdentifierAuthenticationTests
{
    private sealed class User : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }
    private sealed class Account : Model
    {
        public override string KeyName => "key";
        public override bool Incrementing => false;
        public override bool Timestamps => false;
    }
    private sealed class Hasher<T> : IPasswordHasher<T> where T : class
    {
        public int Verifications { get; private set; }
        public int Hashes { get; private set; }
        public string HashPassword(T user, string password) { Hashes++; return "replacement"; }
        public PasswordVerificationResult VerifyHashedPassword(T user, string hashedPassword, string providedPassword)
        { Verifications++; return PasswordVerificationResult.Success; }
    }
    private sealed class IdentifierProvider(Func<object, CancellationToken, Task<ClaimsPrincipal?>> lookup) : IUserIdentifierProvider
    {
        public Task<ClaimsPrincipal?> RetrieveByIdAsync(object identifier, CancellationToken cancellationToken = default) => lookup(identifier, cancellationToken);
    }
    private sealed class AuthenticationService(List<string> observed) : IAuthenticationService
    {
        public ClaimsPrincipal? User { get; private set; }
        public bool Remember { get; private set; }
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
            Task.FromResult(User is null ? AuthenticateResult.NoResult() : AuthenticateResult.Success(new AuthenticationTicket(User, scheme ?? "web")));
        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
        { observed.Add("handler"); User = principal; Remember = properties?.IsPersistent == true; return Task.CompletedTask; }
        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
    }

    [Fact]
    public async Task RetrieveByIdReturnsPrincipalWithoutPasswordValidationOrRehashing()
    {
        using var db = OpenDatabase();
        var hasher = new Hasher<User>();
        var provider = Provider(db, hasher);
        Assert.Equal("1", (await provider.RetrieveByIdAsync(1))!.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        Assert.Null(await provider.RetrieveByIdAsync(999));
        Assert.Equal("3", (await provider.RetrieveByIdAsync(3))!.FindFirst(ClaimTypes.NameIdentifier)!.Value); // Null password is irrelevant to identifier lookup.
        Assert.Equal(0, hasher.Verifications);
        Assert.Equal(0, hasher.Hashes);
    }

    [Fact]
    public async Task StringPrimaryKeysAndAlternateIdentifierColumnsAreSupported()
    {
        using var db = OpenDatabase();
        var accounts = new EloquentCredentialProvider<Account>(db, new Hasher<Account>(), model => Principal((string)model.GetKey()!));
        Assert.Equal("account-a", (await accounts.RetrieveByIdAsync("account-a"))!.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        var users = new EloquentCredentialProvider<User>(db, new Hasher<User>(), model => Principal(model.GetKey()!.ToString()!), identifierColumn: "external_id");
        Assert.Equal("2", (await users.RetrieveByIdAsync("external-b"))!.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        Assert.Null(await users.RetrieveByIdAsync("missing"));
    }

    [Fact]
    public async Task QueryCallbackAppliesToBothIdentifiersAndCredentialLookup()
    {
        using var db = OpenDatabase();
        var provider = Provider(db, new Hasher<User>());
        var callbacks = 0;
        provider.QueryCallback = query => { callbacks++; query.Where("tenant", 20); };
        Assert.Null(await provider.RetrieveByIdAsync(1));
        Assert.Equal("2", (await provider.RetrieveByIdAsync(2))!.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        var principal = await provider.AuthenticateAsync(new Dictionary<string, object?> { ["email"] = "shared", ["password"] = "correct" });
        Assert.Equal("2", principal!.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        Assert.Equal(3, callbacks);
    }

    [Fact]
    public async Task IdentifierLookupRetainsSoftDeleteScopeAndExplicitCallbackOverride()
    {
        using var db = OpenDatabase();
        var provider = Provider(db, new Hasher<User>());
        Assert.Null(await provider.RetrieveByIdAsync(4));
        provider.QueryCallback = query => query.WithTrashed();
        Assert.Equal("4", (await provider.RetrieveByIdAsync(4))!.FindFirst(ClaimTypes.NameIdentifier)!.Value);
    }

    [Fact]
    public async Task CallerTransactionIsUsedForIdentifierReads()
    {
        using var db = OpenDatabase();
        using (var transaction = db.BeginTransaction())
        {
            new SqliteQueryBuilder("users").Insert(db, new Dictionary<string, object?> { ["id"] = 5, ["email"] = "uncommitted" }, transaction);
            Assert.Equal("5", (await Provider(db, new Hasher<User>(), transaction).RetrieveByIdAsync(5))!.FindFirst(ClaimTypes.NameIdentifier)!.Value);
            transaction.Rollback();
        }
        Assert.Null(await Provider(db, new Hasher<User>()).RetrieveByIdAsync(5));
    }

    [Fact]
    public async Task LoginUsingIdSignsInAndEmitsLoginThenAuthenticatedWithoutCredentialEvents()
    {
        using var db = OpenDatabase();
        var observed = new List<string>();
        var events = Observe(observed);
        events.Listen("eloquent.retrieved: " + typeof(User).FullName, _ => { observed.Add("retrieved"); });
        var provider = Provider(db, new Hasher<User>()); provider.EventDispatcher = events;
        var authentication = new AuthenticationService(observed);
        using var services = new ServiceCollection().AddSingleton<IAuthenticationService>(authentication).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        var guard = new AuthenticationGuard(context, "web", events);
        var principal = await guard.LoginUsingIdAsync(provider, 1, remember: true);
        Assert.NotNull(principal);
        Assert.Same(principal, authentication.User);
        Assert.Same(principal, context.User);
        Assert.True(authentication.Remember);
        Assert.Equal(new[] { "retrieved", "handler", "login", "authenticated" }, observed);
    }

    [Fact]
    public async Task OnceUsingIdRequiresNoHandlerAndOnlySetsTheRequestPrincipal()
    {
        using var db = OpenDatabase();
        var observed = new List<string>();
        var context = new DefaultHttpContext();
        var guard = new AuthenticationGuard(context, "web", Observe(observed));
        var principal = await guard.OnceUsingIdAsync(Provider(db, new Hasher<User>()), 1);
        Assert.NotNull(principal);
        Assert.Same(principal, context.User);
        Assert.Equal("1", await guard.IdAsync());
        Assert.Equal(new[] { "authenticated" }, observed);
        Assert.False(context.Response.Headers.ContainsKey("Set-Cookie"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MissingIdentifierPreservesTheExistingRequestUserAndEmitsNoAttemptEvents(bool persist)
    {
        using var db = OpenDatabase();
        var observed = new List<string>();
        var context = new DefaultHttpContext();
        var guard = new AuthenticationGuard(context, "web", Observe(observed));
        var previous = Principal("previous"); guard.SetUser(previous); observed.Clear();
        var provider = Provider(db, new Hasher<User>());
        Assert.Null(persist ? await guard.LoginUsingIdAsync(provider, 999) : await guard.OnceUsingIdAsync(provider, 999));
        Assert.Same(previous, context.User);
        Assert.Same(previous, await guard.UserAsync());
        Assert.Empty(observed);
    }

    [Fact]
    public async Task LookupCancellationIsCheckedBeforeQueryAndAfterProviderReturns()
    {
        using var db = new SqliteConnection();
        using var cancelled = new CancellationTokenSource();
        var provider = Provider(db, new Hasher<User>());
        provider.QueryCallback = _ => cancelled.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => provider.RetrieveByIdAsync(1, cancelled.Token));
        using var later = new CancellationTokenSource();
        var supplied = new IdentifierProvider((_, _) => { later.Cancel(); return Task.FromResult<ClaimsPrincipal?>(Principal("1")); });
        var context = new DefaultHttpContext();
        var guard = new AuthenticationGuard(context);
        var previous = Principal("previous"); guard.SetUser(previous);
        await Assert.ThrowsAsync<OperationCanceledException>(() => guard.OnceUsingIdAsync(supplied, 1, later.Token));
        Assert.Same(previous, context.User);
    }

    [Fact]
    public async Task LookupFailurePropagatesBeforeReplacingThePrincipal()
    {
        using var db = OpenDatabase();
        var provider = Provider(db, new Hasher<User>());
        provider.QueryCallback = query => query.Where("missing_column", 1);
        var context = new DefaultHttpContext();
        var guard = new AuthenticationGuard(context);
        var previous = Principal("previous"); guard.SetUser(previous);
        await Assert.ThrowsAsync<SqliteException>(() => guard.LoginUsingIdAsync(provider, 1));
        Assert.Same(previous, context.User);
    }

    private static EloquentCredentialProvider<User> Provider(DbConnection db, Hasher<User> hasher, DbTransaction? transaction = null) =>
        new(db, hasher, model => Principal(model.GetKey()!.ToString()!), transaction: transaction);
    private static ClaimsPrincipal Principal(string id) => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "web"));
    private static EventDispatcher Observe(List<string> observed)
    {
        var events = new EventDispatcher();
        events.Listen<AuthenticationAttempting>(_ => { observed.Add("attempting"); });
        events.Listen<AuthenticationValidated>(_ => { observed.Add("validated"); });
        events.Listen<AuthenticationFailed>(_ => { observed.Add("failed"); });
        events.Listen<AuthenticationLogin>(_ => { observed.Add("login"); });
        events.Listen<AuthenticationAuthenticated>(_ => { observed.Add("authenticated"); });
        return events;
    }
    private static SqliteConnection OpenDatabase()
    {
        var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE users (id INTEGER PRIMARY KEY, email TEXT, password TEXT, tenant INTEGER, external_id TEXT, deleted_at TEXT);
            INSERT INTO users VALUES (1,'shared','hash',10,'external-a',NULL),(2,'shared','hash',20,'external-b',NULL),
                (3,'no password',NULL,10,'external-c',NULL),(4,'deleted','hash',10,'external-d','2020-01-01');
            CREATE TABLE accounts (key TEXT PRIMARY KEY);
            INSERT INTO accounts VALUES ('account-a');
            """;
        command.ExecuteNonQuery();
        return db;
    }
}
