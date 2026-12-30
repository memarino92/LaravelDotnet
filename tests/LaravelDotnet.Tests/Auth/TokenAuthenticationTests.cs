using System.Security.Claims;
using System.Text;
using LaravelDotnet.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using LaravelDotnet.Database.Eloquent;
using Microsoft.AspNetCore.Identity;

namespace LaravelDotnet.Tests.Auth;

// AuthTokenGuardTest query/header/Bearer/custom-key/hashed-token/validation cases.
public sealed class TokenAuthenticationTests
{
    private sealed class Lookup : IUserTokenProvider
    {
        public int Calls { get; private set; }
        public string? Key { get; private set; }
        public string? Token { get; private set; }
        public Task<ClaimsPrincipal?> RetrieveByTokenAsync(string storageKey, string token, CancellationToken cancellationToken = default)
        { Calls++; Key = storageKey; Token = token; return Task.FromResult(token == "invalid" ? null : Principal()); }
    }
    private sealed class User : Model
    {
        public override bool Timestamps => false;
        public override bool UsesSoftDeletes => true;
    }
    private sealed class NoPasswordHasher : IPasswordHasher<User>
    {
        public string HashPassword(User user, string password) => throw new InvalidOperationException("Password hashing must not run");
        public PasswordVerificationResult VerifyHashedPassword(User user, string hash, string password) => throw new InvalidOperationException("Password verification must not run");
    }
    private static ClaimsPrincipal Principal() => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "1")], "api"));
    private static DefaultHttpContext Request(string? query = null, string? header = null, string? body = null, string contentType = "application/json")
    {
        var context = new DefaultHttpContext();
        if (query is not null) context.Request.QueryString = new QueryString(query);
        if (header is not null) context.Request.Headers.Authorization = header;
        if (body is not null)
        {
            context.Request.Method = "POST"; context.Request.ContentType = contentType;
            context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body)); context.Request.ContentLength = context.Request.Body.Length;
        }
        return context;
    }
    [Theory]
    [InlineData("?api_token=query", "Bearer header", "{\"api_token\":\"body\"}", "query")]
    [InlineData(null, "Bearer header", "{\"api_token\":\"body\"}", "body")]
    [InlineData(null, "Bearer header", null, "header")]
    [InlineData("?api_token=0", "Bearer header", null, "header")]
    [InlineData("?api_token=", "Bearer header", null, "header")]
    [InlineData(null, null, "api_token=form", "form")]
    public async Task RequestSourcesFollowLaravelPrecedence(string? query, string? header, string? body, string expected)
    {
        var lookup = new Lookup(); var context = Request(query, header, body, body?.StartsWith('{') == false ? "application/x-www-form-urlencoded" : "application/json");
        Assert.NotNull(await new TokenCredentialProvider(lookup).AuthenticateRequestAsync(context.Request));
        Assert.Equal(expected, lookup.Token); Assert.Equal("api_token", lookup.Key); Assert.Equal(1, lookup.Calls);
        if (body?.StartsWith('{') == true) Assert.Equal(0, context.Request.Body.Position);
    }
    [Fact]
    public async Task BasicPasswordCanSupplyTokenIncludingColon()
    {
        var lookup = new Lookup(); var header = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("username:foo:bar"));
        Assert.NotNull(await new TokenCredentialProvider(lookup).AuthenticateRequestAsync(Request(header: header).Request));
        Assert.Equal("foo:bar", lookup.Token);
    }
    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData(null)]
    [InlineData(123)]
    public async Task InvalidCredentialTokensDoNotCallLookup(object? token)
    {
        var lookup = new Lookup(); var provider = new TokenCredentialProvider(lookup);
        Assert.Null(await provider.AuthenticateAsync(new Dictionary<string, object?> { ["api_token"] = token }));
        Assert.Null(await provider.AuthenticateAsync(new Dictionary<string, object?>())); Assert.Equal(0, lookup.Calls);
    }
    [Fact]
    public async Task ArrayQueryTokenBlocksFallbackAndIsRejected()
    {
        var lookup = new Lookup();
        Assert.Null(await new TokenCredentialProvider(lookup).AuthenticateRequestAsync(Request("?api_token[]=x", "Bearer header").Request));
        Assert.Equal(0, lookup.Calls);
    }
    [Fact]
    public async Task HashModeAndCustomKeysApplyToRequestAndCredentialValidation()
    {
        var lookup = new Lookup(); var provider = new TokenCredentialProvider(lookup, "key", "stored_token", hashTokens: true);
        Assert.NotNull(await provider.AuthenticateRequestAsync(Request("?key=foo").Request));
        Assert.Equal("stored_token", lookup.Key);
        Assert.Equal("2c26b46b68ffc68ff99b453c1d30413413422d706483bfa0f98a5e886266e7ae", lookup.Token);
        Assert.NotNull(await provider.AuthenticateAsync(new Dictionary<string, object?> { ["key"] = "foo" }));
        Assert.Equal(2, lookup.Calls);
    }
    [Fact]
    public async Task RejectedLookupRemainsUnauthenticated()
    {
        Assert.Null(await new TokenCredentialProvider(new Lookup()).AuthenticateAsync(new Dictionary<string, object?> { ["api_token"] = "invalid" }));
    }
    [Fact]
    public async Task CancellationStopsBeforeLookup()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel(); var lookup = new Lookup();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new TokenCredentialProvider(lookup).AuthenticateRequestAsync(Request("?api_token=foo").Request, cancellation.Token));
        Assert.Equal(0, lookup.Calls);
    }
    [Fact]
    public async Task TokenSchemeUsesRequestScopedProviderAndHandlerCache()
    {
        var services = new ServiceCollection(); services.AddLogging(); services.AddScoped<Lookup>();
        services.AddAuthentication("api").AddTokenGuard("api", scope => new TokenCredentialProvider(scope.GetRequiredService<Lookup>()));
        using var root = services.BuildServiceProvider(); using var scope = root.CreateScope();
        var context = Request(header: "Bearer foo"); context.RequestServices = scope.ServiceProvider;
        var guard = new AuthenticationGuard(context, "api"); Assert.Equal("1", await guard.IdAsync());
        guard.ForgetUser(); Assert.True(await guard.CheckAsync()); Assert.Equal(1, scope.ServiceProvider.GetRequiredService<Lookup>().Calls);
        Assert.False(context.Response.Headers.ContainsKey("Set-Cookie"));
    }
    [Fact]
    public async Task HttpTokenEndpointsChallengeGuestsAndAuthenticateBodyAndHeaderWithoutCookies()
    {
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddScoped<Lookup>();
        builder.Services.AddAuthentication("api").AddTokenGuard("api", services => new TokenCredentialProvider(services.GetRequiredService<Lookup>()));
        builder.Services.AddLaravelAuthentication();
        await using var app = builder.Build(); app.UseAuthentication();
        app.MapPost("/token", (HttpContext context) => context.User.FindFirst(ClaimTypes.NameIdentifier)!.Value).WithAuthentication("api");
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var guest = await client.PostAsync("/token", null); Assert.Equal(System.Net.HttpStatusCode.Unauthorized, guest.StatusCode);
        using var invalid = await client.PostAsync("/token?api_token=invalid", null); Assert.Equal(System.Net.HttpStatusCode.Unauthorized, invalid.StatusCode);
        using var body = await client.PostAsync("/token", new StringContent("{\"api_token\":\"foo\"}", Encoding.UTF8, "application/json"));
        Assert.Equal("1", await body.Content.ReadAsStringAsync()); Assert.False(body.Headers.Contains("Set-Cookie"));
        client.DefaultRequestHeaders.Authorization = new("Bearer", "foo");
        using var header = await client.PostAsync("/token", null); Assert.Equal("1", await header.Content.ReadAsStringAsync());
        Assert.False(header.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task EloquentLookupUsesScopesCallbackTransactionAndNeverPasswordHasher()
    {
        using var db = new SqliteConnection("Data Source=:memory:"); db.Open();
        using var command = db.CreateCommand(); command.CommandText = """
            CREATE TABLE users (id INTEGER PRIMARY KEY, api_token TEXT, tenant INTEGER, deleted_at TEXT);
            INSERT INTO users VALUES (1,'foo',10,NULL),(2,'deleted',10,'2020-01-01'),(3,'other',20,NULL);
            """; command.ExecuteNonQuery();
        using var transaction = db.BeginTransaction();
        var provider = new EloquentCredentialProvider<User>(db, new NoPasswordHasher(), _ => Principal(), transaction: transaction);
        provider.QueryCallback = query => query.Where("tenant", 10);
        Assert.NotNull(await provider.RetrieveByTokenAsync("api_token", "foo"));
        Assert.Null(await provider.RetrieveByTokenAsync("api_token", "deleted")); Assert.Null(await provider.RetrieveByTokenAsync("api_token", "other"));
        provider.QueryCallback = query => query.WithTrashed(); Assert.NotNull(await provider.RetrieveByTokenAsync("api_token", "deleted"));
        transaction.Rollback();
    }
}
