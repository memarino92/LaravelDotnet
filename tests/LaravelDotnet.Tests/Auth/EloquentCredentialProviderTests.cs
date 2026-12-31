using System.Security.Claims;
using LaravelDotnet.Auth;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

public sealed class EloquentCredentialProviderTests
{
    private sealed class CurrentHasher : IPasswordHasher<User>
    {
        public int Verifications { get; private set; }
        public string HashPassword(User user, string password) => throw new InvalidOperationException("Must not rehash.");
        public PasswordVerificationResult VerifyHashedPassword(User user, string hash, string password)
        { Verifications++; Assert.Equal("stored", hash); return password == "correct" ? PasswordVerificationResult.SuccessRehashNeeded : PasswordVerificationResult.Failed; }
    }

    [Fact]
    public async Task CurrentPasswordLookupUsesPrincipalIdentifierAndDoesNotRehashOrSave()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        new SqliteSchemaBuilder(db).Create("users", table => { table.Id(); table.String("password"); });
        var user = new User(); user["password"] = "stored"; user.Save(db); var hasher = new CurrentHasher();
        var provider = new EloquentCredentialProvider<User>(db, hasher, _ => throw new InvalidOperationException("Must not create a principal."));
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.GetKey()!.ToString()!)], "current"));
        Assert.True(await provider.VerifyPasswordAsync(principal, "correct")); Assert.False(await provider.VerifyPasswordAsync(principal, "wrong"));
        Assert.Equal("stored", Model.Query<User>(db).First()!["password"]); Assert.Equal(2, hasher.Verifications);
        Assert.False(await provider.VerifyPasswordAsync(new ClaimsPrincipal(new ClaimsIdentity()), "correct")); Assert.Equal(2, hasher.Verifications);
    }

    private sealed class User : Model
    {
        public override bool Timestamps => false;
    }

    [Fact]
    public async Task LooksUpUsersAndVerifiesIdentityPasswordHashes()
    {
        using var db = new SqliteConnection("Data Source=:memory:");
        db.Open();
        new SqliteSchemaBuilder(db).Create("users", table =>
        {
            table.Id();
            table.String("email");
            table.String("password");
        });
        var user = new User();
        var hasher = new PasswordHasher<User>();
        user["email"] = "taylor@example.com";
        user["password"] = hasher.HashPassword(user, "correct-password");
        user.Save(db);
        var provider = new EloquentCredentialProvider<User>(db, hasher, model =>
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, model.GetKey()!.ToString()!)], "web")));
        var credentials = new Dictionary<string, object?> { ["email"] = "taylor@example.com", ["password"] = "correct-password" };
        Assert.Equal("1", (await provider.AuthenticateAsync(credentials))!.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        credentials["password"] = "wrong";
        Assert.Null(await provider.AuthenticateAsync(credentials));
        credentials["email"] = "missing@example.com";
        Assert.Null(await provider.AuthenticateAsync(credentials));
        Assert.Null(await provider.AuthenticateAsync(new Dictionary<string, object?> { ["password"] = "correct-password" }));
    }
}
