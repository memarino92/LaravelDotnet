using System.Security.Claims;
using System.Text;
using LaravelDotnet.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// AuthGuardTest Basic valid, already-logged-in, failure and extra-condition cases.
public sealed class BasicAuthenticationTests
{
    private sealed class Provider : ICredentialProvider
    {
        public IReadOnlyDictionary<string, object?>? Credentials { get; private set; }
        public bool Valid { get; set; } = true;
        public Task<ClaimsPrincipal?> AuthenticateAsync(IReadOnlyDictionary<string, object?> credentials, CancellationToken cancellationToken = default)
        { Credentials = credentials; return Task.FromResult(Valid ? Principal("candidate") : null); }
    }
    private sealed class Handler : IAuthenticationService
    {
        public int SignIns { get; private set; }
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) => Task.FromResult(AuthenticateResult.NoResult());
        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
        { SignIns++; Assert.False(properties!.IsPersistent); return Task.CompletedTask; }
        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new InvalidOperationException();
        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new InvalidOperationException();
        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new InvalidOperationException();
    }
    private static ClaimsPrincipal Principal(string name) => new(new ClaimsIdentity([new Claim(ClaimTypes.Name, name)], "web"));
    private static string Header(string value) => "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(value));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ValidCredentialsUseCorrectPersistenceAndAllowColonsInPassword(bool persist)
    {
        var handler = new Handler();
        using var services = new ServiceCollection().AddSingleton<IAuthenticationService>(handler).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        context.Request.Headers.Authorization = Header("foo@bar.com:secret:more");
        var guard = new AuthenticationGuard(context, "web"); var provider = new Provider();
        var result = persist ? await guard.BasicAsync(provider) : await guard.OnceBasicAsync(provider);
        Assert.Null(result); Assert.Equal(persist ? 1 : 0, handler.SignIns);
        Assert.Equal("foo@bar.com", provider.Credentials!["email"]);
        Assert.Equal("secret:more", provider.Credentials["password"]);
        Assert.Equal("candidate", (await guard.UserAsync())!.Identity!.Name);
        Assert.Equal("candidate", context.User.Identity!.Name);
    }
    [Fact]
    public async Task PersistedBasicSkipsLookupForAlreadyAuthenticatedUser()
    {
        var context = new DefaultHttpContext(); var guard = new AuthenticationGuard(context);
        var previous = Principal("previous"); guard.SetUser(previous); var provider = new Provider();
        Assert.Null(await guard.BasicAsync(provider)); Assert.Null(provider.Credentials);
        Assert.Same(previous, await guard.UserAsync());
    }
    [Fact]
    public async Task OnceBasicRevalidatesAndPreservesExistingUserOnFailure()
    {
        var context = new DefaultHttpContext(); context.Request.Headers.Authorization = Header("user:wrong");
        var guard = new AuthenticationGuard(context); var previous = Principal("previous"); guard.SetUser(previous);
        var provider = new Provider { Valid = false };
        var result = await guard.OnceBasicAsync(provider); Assert.NotNull(result);
        await result.ExecuteAsync(context);
        Assert.Equal(401, context.Response.StatusCode); Assert.Equal("Basic", context.Response.Headers.WWWAuthenticate.ToString());
        Assert.NotNull(provider.Credentials); Assert.Same(previous, await guard.UserAsync());
    }
    [Fact]
    public async Task CustomFieldAndExtraArrayConditionsArePassedToProviderWithOverrideSemantics()
    {
        var context = new DefaultHttpContext(); context.Request.Headers.Authorization = Header("original:secret");
        var provider = new Provider(); var groups = new[] { 1, 2, 3 };
        Assert.Null(await new AuthenticationGuard(context).OnceBasicAsync(provider, "username",
            new Dictionary<string, object?> { ["active"] = 1, ["type"] = groups, ["username"] = "override" }));
        Assert.Equal("override", provider.Credentials!["username"]); Assert.Equal(1, provider.Credentials["active"]);
        Assert.Same(groups, provider.Credentials["type"]); Assert.False(provider.Credentials.ContainsKey("email"));
    }
    [Theory]
    [InlineData("")]
    [InlineData("Bearer abc")]
    [InlineData("Basic !invalid!")]
    [InlineData("Basic dXNlcg==")]
    [InlineData("Basic /zo=")]
    [InlineData("Basic dXNlcjoK")]
    public async Task InvalidHeadersChallengeWithoutCallingProvider(string header)
    {
        var context = new DefaultHttpContext(); context.Request.Headers.Authorization = header;
        var provider = new Provider(); var result = await new AuthenticationGuard(context).OnceBasicAsync(provider);
        Assert.NotNull(result); await result.ExecuteAsync(context);
        Assert.Equal(401, context.Response.StatusCode); Assert.Equal("Basic", context.Response.Headers.WWWAuthenticate.ToString());
        Assert.Null(provider.Credentials);
    }
    [Fact]
    public async Task CancelledRequestDoesNotCallProvider()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var context = new DefaultHttpContext(); context.Request.Headers.Authorization = Header("user:secret"); var provider = new Provider();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new AuthenticationGuard(context).OnceBasicAsync(provider, cancellationToken: cancellation.Token));
        Assert.Null(provider.Credentials);
    }
}
