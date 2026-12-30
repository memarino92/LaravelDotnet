using System.Collections;
using System.Security.Claims;
using LaravelDotnet.Auth;
using LaravelDotnet.Database.Eloquent;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// Pinned AuthEloquentUserProviderTest credential arrays and callback cases.
public sealed class CredentialQueryFilterTests
{
    private sealed class User : Model { public override bool Timestamps => false; }
    private sealed class Hasher : IPasswordHasher<User>
    {
        public int Verifications { get; private set; }
        public string HashPassword(User user, string password) => throw new InvalidOperationException();
        public PasswordVerificationResult VerifyHashedPassword(User user, string hash, string password)
        { Verifications++; return password == "plain" ? PasswordVerificationResult.Success : PasswordVerificationResult.Failed; }
    }
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task CollectionCredentialsSelectMatchingUser(int kind)
    {
        using var db = Open();
        object groups = kind switch
        {
            0 => new[] { 20, 30 },
            1 => new List<int> { 20, 30 },
            2 => Enumerable.Range(20, 2),
            _ => new Hashtable { ["first"] = 20, ["second"] = 30 }
        };
        var provider = Provider(db, new Hasher());
        Assert.Equal("2", (await provider.AuthenticateAsync(Credentials(("team", groups))))!.Identity!.Name);
    }
    [Fact]
    public async Task EmptyCollectionDoesNotValidateAnyPassword()
    {
        using var db = Open(); var hasher = new Hasher();
        Assert.Null(await Provider(db, hasher).AuthenticateAsync(Credentials(("team", Array.Empty<int>()))));
        Assert.Equal(0, hasher.Verifications);
    }
    [Fact]
    public async Task CallbackComposesWithScalarAndProviderConstraints()
    {
        using var db = Open(); var provider = Provider(db, new Hasher());
        provider.QueryCallback = query => query.Where("email", "shared");
        Action<ModelQuery<User>> callback = query => query.QueryBuilder.WhereIn("team", new[] { 20, 30 });
        Assert.Equal("2", (await provider.AuthenticateAsync(Credentials(("filter", callback), ("id", 2))))!.Identity!.Name);
        Assert.Null(await provider.AuthenticateAsync(Credentials(("filter", callback), ("id", 1))));
    }
    [Fact]
    public async Task PasswordNamedCallbacksAreExcluded()
    {
        using var db = Open(); var called = false;
        Action<ModelQuery<User>> ignored = _ => called = true;
        Assert.NotNull(await Provider(db, new Hasher()).AuthenticateAsync(Credentials(("id", 1), ("api_password", ignored))));
        Assert.False(called);
        Assert.Null(await Provider(db, new Hasher()).AuthenticateAsync(Credentials(("api_password", ignored))));
    }
    [Fact]
    public async Task CallbackCancellationStopsBeforeQueryExecution()
    {
        using var db = Open(); using var cancellation = new CancellationTokenSource(); var hasher = new Hasher();
        Action<ModelQuery<User>> callback = query => { query.Where("missing_column", 1); cancellation.Cancel(); };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Provider(db, hasher).AuthenticateAsync(Credentials(("filter", callback)), cancellation.Token));
        Assert.Equal(0, hasher.Verifications);
    }
    [Fact]
    public async Task StringAndBlobCredentialsRemainScalar()
    {
        using var db = Open();
        Assert.Equal("1", (await Provider(db, new Hasher()).AuthenticateAsync(Credentials(("email", "shared"), ("token", new byte[] { 1, 2 }))))!.Identity!.Name);
    }
    [Fact]
    public async Task CallbackErrorsPropagateWithoutPasswordVerification()
    {
        using var db = Open(); var hasher = new Hasher();
        Action<ModelQuery<User>> callback = _ => throw new InvalidOperationException("filter");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Provider(db, hasher).AuthenticateAsync(Credentials(("filter", callback))));
        Assert.Equal("filter", error.Message); Assert.Equal(0, hasher.Verifications);
    }
    private static Dictionary<string, object?> Credentials(params (string Key, object? Value)[] filters)
    {
        var credentials = filters.ToDictionary(pair => pair.Key, pair => pair.Value);
        credentials["password"] = "plain"; return credentials;
    }
    private static EloquentCredentialProvider<User> Provider(SqliteConnection db, Hasher hasher) =>
        new(db, hasher, model => new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, model.GetKey()!.ToString()!)], "web")));
    private static SqliteConnection Open()
    {
        var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using var command = db.CreateCommand();
        command.CommandText = """
            CREATE TABLE users (id INTEGER PRIMARY KEY, email TEXT, team INTEGER, password TEXT, token BLOB);
            INSERT INTO users VALUES (1,'shared',10,'hash',X'0102'),(2,'shared',20,'hash',X'0304');
            """;
        command.ExecuteNonQuery(); return db;
    }
}
