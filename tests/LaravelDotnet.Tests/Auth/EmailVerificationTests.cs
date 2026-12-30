using System.Net;
using System.Security.Claims;
using LaravelDotnet.Auth;
using LaravelDotnet.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// EnsureEmailIsVerified middleware response branches and configurable redirect route.
public sealed class EmailVerificationTests
{
    private sealed class Store : IUserEmailStore<IdentityUser>
    {
        public void Dispose() { }
        public Task<IdentityUser?> FindByIdAsync(string id, CancellationToken token) => Task.FromResult<IdentityUser?>(id == "missing" ? null : new IdentityUser { Id = id, EmailConfirmed = id == "verified" });
        public Task<bool> GetEmailConfirmedAsync(IdentityUser user, CancellationToken token) => Task.FromResult(user.EmailConfirmed);
        public Task<string> GetUserIdAsync(IdentityUser user, CancellationToken token) => Task.FromResult(user.Id);
        public Task<string?> GetEmailAsync(IdentityUser user, CancellationToken token) => Task.FromResult(user.Email);
        public Task SetEmailAsync(IdentityUser user, string? email, CancellationToken token) => throw new NotSupportedException();
        public Task SetEmailConfirmedAsync(IdentityUser user, bool confirmed, CancellationToken token) => throw new NotSupportedException();
        public Task<IdentityUser?> FindByEmailAsync(string email, CancellationToken token) => throw new NotSupportedException();
        public Task<string?> GetNormalizedEmailAsync(IdentityUser user, CancellationToken token) => throw new NotSupportedException();
        public Task SetNormalizedEmailAsync(IdentityUser user, string? email, CancellationToken token) => throw new NotSupportedException();
        public Task<string?> GetUserNameAsync(IdentityUser user, CancellationToken token) => Task.FromResult(user.UserName);
        public Task SetUserNameAsync(IdentityUser user, string? name, CancellationToken token) => throw new NotSupportedException();
        public Task<string?> GetNormalizedUserNameAsync(IdentityUser user, CancellationToken token) => throw new NotSupportedException();
        public Task SetNormalizedUserNameAsync(IdentityUser user, string? name, CancellationToken token) => throw new NotSupportedException();
        public Task<IdentityResult> CreateAsync(IdentityUser user, CancellationToken token) => throw new NotSupportedException();
        public Task<IdentityResult> UpdateAsync(IdentityUser user, CancellationToken token) => throw new NotSupportedException();
        public Task<IdentityResult> DeleteAsync(IdentityUser user, CancellationToken token) => throw new NotSupportedException();
        public Task<IdentityUser?> FindByNameAsync(string name, CancellationToken token) => throw new NotSupportedException();
    }
    private sealed class Fixture : IAsyncDisposable
    {
        public WebApplication App { get; }
        public HttpClient Client { get; private set; } = null!;
        public int Lookups { get; private set; }
        public int Calls { get; private set; }
        public Fixture()
        {
            var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddDistributedMemoryCache(); builder.Services.AddSession();
            builder.Services.AddIdentityCore<IdentityUser>().AddUserStore<Store>();
            builder.Services.AddAuthentication("api").AddRequestGuard("api", context => context.Request.Headers["X-User"].FirstOrDefault() is { } id
                ? new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], "api")) : null);
            builder.Services.AddLaravelAuthentication();
            App = builder.Build(); App.UseLaravelSession(); App.UseAuthentication();
            App.MapGet("/verified", () => { Calls++; return "allowed"; }).WithVerifiedEmail(async (context, token) =>
            {
                token.ThrowIfCancellationRequested(); Lookups++; await Task.Yield(); return context.User.FindFirst(ClaimTypes.NameIdentifier)!.Value == "verified";
            });
            App.MapGet("/identity", () => "allowed").WithVerifiedEmail<IdentityUser>();
            App.MapGet("/custom", () => "allowed").WithVerifiedEmail(_ => false, "custom.notice");
            App.MapGet("/notice", () => "verify").WithName("verification.notice");
            App.MapGet("/custom-notice", () => "verify").WithName("custom.notice");
            App.MapGet("/intended", (HttpContext context) => context.GetIntendedUrl() ?? "none");
        }
        public async Task Start(string? user = null)
        {
            await App.StartAsync(); Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new CookieContainer() })
            { BaseAddress = new Uri(App.Urls.Single()) }; if (user is not null) Client.DefaultRequestHeaders.Add("X-User", user);
        }
        public async ValueTask DisposeAsync() { Client?.Dispose(); await App.DisposeAsync(); }
    }
    [Theory]
    [InlineData("verified", 200)]
    [InlineData("unverified", 403)]
    [InlineData(null, 403)]
    public async Task JsonRequestsAllowOnlyAuthenticatedVerifiedUsers(string? user, int status)
    {
        await using var fixture = new Fixture(); await fixture.Start(user); fixture.Client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        using var response = await fixture.Client.GetAsync("/verified"); Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal(user is null ? 0 : 1, fixture.Lookups); Assert.Equal(status == 200 ? 1 : 0, fixture.Calls);
        if (status == 403) Assert.Equal("{\"message\":\"Your email address is not verified.\"}", await response.Content.ReadAsStringAsync());
        Assert.Equal("none", await fixture.Client.GetStringAsync("/intended"));
    }
    [Theory]
    [InlineData(null)]
    [InlineData("unverified")]
    public async Task HtmlGuestsAndUnverifiedUsersRedirectAndSaveIntendedUrl(string? user)
    {
        await using var fixture = new Fixture(); await fixture.Start(user);
        using var response = await fixture.Client.GetAsync("/verified?tab=one"); Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/notice", response.Headers.Location!.OriginalString);
        Assert.Equal(new Uri(fixture.Client.BaseAddress!, "/verified?tab=one").AbsoluteUri, await fixture.Client.GetStringAsync("/intended"));
    }
    [Fact]
    public async Task CustomNoticeRouteAndSynchronousCallbackAreSupported()
    {
        await using var fixture = new Fixture(); await fixture.Start("unverified");
        using var response = await fixture.Client.GetAsync("/custom"); Assert.Equal("/custom-notice", response.Headers.Location!.OriginalString);
    }
    [Theory]
    [InlineData("verified", 200)]
    [InlineData("unverified", 403)]
    [InlineData("missing", 403)]
    public async Task IdentityAdapterUsesUserStoreEmailConfirmation(string user, int status)
    {
        await using var fixture = new Fixture(); await fixture.Start(user); fixture.Client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        using var response = await fixture.Client.GetAsync("/identity"); Assert.Equal(status, (int)response.StatusCode);
    }
}
