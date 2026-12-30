using System.Net;
using LaravelDotnet.Auth;
using LaravelDotnet.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests;

// RoutingRedirectorTest guest/current/previous/intended/fallback and get/set cases.
public sealed class SessionRedirectTests
{
    private sealed class Fixture : IAsyncDisposable
    {
        public WebApplication App { get; }
        public HttpClient Client { get; private set; } = null!;
        public Fixture()
        {
            var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddDistributedMemoryCache(); builder.Services.AddSession();
            App = builder.Build(); App.UseLaravelSession();
            App.MapGet("/guest", (HttpContext context) => context.RedirectGuest("/login"));
            App.MapPost("/guest", (HttpContext context) => context.RedirectGuest("/login"));
            App.MapGet("/resume/{status:int}", (HttpContext context, int status) => context.RedirectIntended("/fallback", status,
                new Dictionary<string, string> { ["X-Redirect"] = "intended" }));
            App.MapGet("/peek", (HttpContext context) => context.GetIntendedUrl() ?? "none");
            App.MapPost("/seed", (HttpContext context) =>
            {
                Assert.Same(context, context.SetIntendedUrl("/account?tab=security&mode=full")); return Results.NoContent();
            });
            App.MapPost("/previous", (HttpContext context) => { context.LaravelSession().Put("_previous.url", "https://example.test/previous"); return Results.NoContent(); });
            App.MapGet("/secure", () => "protected").WithPasswordConfirmation();
            App.MapGet("/password-confirm", () => "confirmation").WithName("password.confirm");
            App.MapPost("/password-confirm", (HttpContext context) => { context.ConfirmPassword(); return context.RedirectIntended(); });
        }
        public async Task Start()
        {
            await App.StartAsync(); Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new CookieContainer() })
            { BaseAddress = new Uri(App.Urls.Single()) };
        }
        public async ValueTask DisposeAsync() { Client?.Dispose(); await App.DisposeAsync(); }
    }
    [Fact]
    public async Task GuestStoresFullCurrentGetUrlAndIntendedRedirectConsumesItOnce()
    {
        await using var fixture = new Fixture(); await fixture.Start();
        using var guest = await fixture.Client.GetAsync("/guest?tab=one");
        Assert.Equal(HttpStatusCode.Found, guest.StatusCode); Assert.Equal("/login", guest.Headers.Location!.OriginalString);
        var intended = new Uri(fixture.Client.BaseAddress!, "/guest?tab=one").AbsoluteUri;
        Assert.Equal(intended, await fixture.Client.GetStringAsync("/peek"));
        using var resume = await fixture.Client.GetAsync("/resume/302"); Assert.Equal(intended, resume.Headers.Location!.AbsoluteUri);
        Assert.Equal("none", await fixture.Client.GetStringAsync("/peek"));
        using var fallback = await fixture.Client.GetAsync("/resume/302"); Assert.Equal("/fallback", fallback.Headers.Location!.OriginalString);
    }
    [Theory]
    [InlineData(301)]
    [InlineData(302)]
    [InlineData(303)]
    [InlineData(307)]
    [InlineData(308)]
    public async Task IntendedHonorsStatusHeadersAndEscapesHtmlWithoutChangingLocation(int status)
    {
        await using var fixture = new Fixture(); await fixture.Start();
        using var seed = await fixture.Client.PostAsync("/seed", null);
        Assert.Equal("/account?tab=security&mode=full", await fixture.Client.GetStringAsync("/peek"));
        using var response = await fixture.Client.GetAsync("/resume/" + status);
        Assert.Equal(status, (int)response.StatusCode); Assert.Equal("/account?tab=security&mode=full", response.Headers.Location!.OriginalString);
        Assert.Equal("intended", Assert.Single(response.Headers.GetValues("X-Redirect")));
        Assert.Contains("&amp;", await response.Content.ReadAsStringAsync()); Assert.Equal("none", await fixture.Client.GetStringAsync("/peek"));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PostAndJsonGetUseReferrerInsteadOfCurrentUrl(bool jsonGet)
    {
        await using var fixture = new Fixture(); await fixture.Start();
        using var request = new HttpRequestMessage(jsonGet ? HttpMethod.Get : HttpMethod.Post, "/guest");
        request.Headers.Referrer = new Uri(fixture.Client.BaseAddress!, "/previous"); if (jsonGet) request.Headers.Accept.ParseAdd("application/json");
        using var response = await fixture.Client.SendAsync(request); Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal(request.Headers.Referrer.AbsoluteUri, await fixture.Client.GetStringAsync("/peek"));
    }
    [Fact]
    public async Task MissingReferrerUsesPreviousSessionUrl()
    {
        await using var fixture = new Fixture(); await fixture.Start();
        using var previous = await fixture.Client.PostAsync("/previous", null);
        using var response = await fixture.Client.PostAsync("/guest", null);
        Assert.Equal("https://example.test/previous", await fixture.Client.GetStringAsync("/peek"));
    }
    [Fact]
    public async Task PasswordConfirmationReturnsToSensitivePageAndConsumesIntention()
    {
        await using var fixture = new Fixture(); await fixture.Start();
        using var protectedPage = await fixture.Client.GetAsync("/secure"); Assert.Equal("/password-confirm", protectedPage.Headers.Location!.OriginalString);
        using var confirmed = await fixture.Client.PostAsync("/password-confirm", null);
        Assert.Equal(new Uri(fixture.Client.BaseAddress!, "/secure").AbsoluteUri, confirmed.Headers.Location!.AbsoluteUri);
        Assert.Equal("protected", await fixture.Client.GetStringAsync("/secure")); Assert.Equal("none", await fixture.Client.GetStringAsync("/peek"));
    }
}
