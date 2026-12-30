using System.Net;
using LaravelDotnet.Auth;
using LaravelDotnet.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

// RequirePasswordTest recent/expired/custom-route/JSON/configured-timeout cases.
public sealed class PasswordConfirmationTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private sealed class Fixture : IAsyncDisposable
    {
        public Clock Clock { get; } = new();
        public WebApplication App { get; }
        public HttpClient Client { get; private set; } = null!;
        public int Calls { get; private set; }
        public Fixture(TimeSpan? configuredTimeout = null)
        {
            var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddDistributedMemoryCache(); builder.Services.AddSession(); builder.Services.AddSingleton<TimeProvider>(Clock);
            if (configuredTimeout.HasValue) builder.Services.Configure<PasswordConfirmationOptions>(options => options.Timeout = configuredTimeout.Value);
            App = builder.Build(); App.UseLaravelSession();
            App.MapPost("/confirm", (HttpContext context) => { context.ConfirmPassword(); return Results.NoContent(); });
            App.MapGet("/confirmed-at", (HttpContext context) => context.LaravelSession().Get<long>("auth.password_confirmed_at"));
            App.MapGet("/intended", (HttpContext context) => context.LaravelSession().Get<string>("url.intended") ?? "none");
            App.MapGet("/password-confirm", () => "confirm").WithName("password.confirm");
            App.MapGet("/custom-confirm", () => "custom").WithName("custom.confirm");
            App.MapGet("/sensitive", () => { Calls++; return "protected"; }).WithPasswordConfirmation();
            App.MapGet("/custom", () => "protected").WithPasswordConfirmation("custom.confirm", TimeSpan.FromSeconds(10));
            App.MapPost("/sensitive", () => "protected").WithPasswordConfirmation();
        }
        public async Task Start()
        {
            await App.StartAsync(); Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new CookieContainer() })
            { BaseAddress = new Uri(App.Urls.Single()) };
        }
        public async ValueTask DisposeAsync() { Client?.Dispose(); await App.DisposeAsync(); }
    }
    [Fact]
    public async Task RecentConfirmationAllowsAndPersistsTimestampUntilStrictTimeoutBoundary()
    {
        await using var fixture = new Fixture(); await fixture.Start();
        using var confirm = await fixture.Client.PostAsync("/confirm", null); Assert.Equal(HttpStatusCode.NoContent, confirm.StatusCode);
        Assert.Equal("1800000000", await fixture.Client.GetStringAsync("/confirmed-at"));
        fixture.Clock.Now += TimeSpan.FromHours(3); Assert.Equal("protected", await fixture.Client.GetStringAsync("/sensitive"));
        fixture.Clock.Now += TimeSpan.FromSeconds(1); using var expired = await fixture.Client.GetAsync("/sensitive");
        Assert.Equal(HttpStatusCode.Found, expired.StatusCode); Assert.Equal("/password-confirm", expired.Headers.Location!.OriginalString);
        Assert.Equal(1, fixture.Calls);
    }
    [Fact]
    public async Task MissingConfirmationRedirectsAndRecordsFullIntendedUrl()
    {
        await using var fixture = new Fixture(); await fixture.Start();
        using var response = await fixture.Client.GetAsync("/sensitive?tab=security");
        Assert.Equal(HttpStatusCode.Found, response.StatusCode); Assert.Equal("/password-confirm", response.Headers.Location!.OriginalString);
        Assert.Equal(new Uri(fixture.Client.BaseAddress!, "/sensitive?tab=security").AbsoluteUri, await fixture.Client.GetStringAsync("/intended"));
        Assert.Equal(0, fixture.Calls);
    }
    [Theory]
    [InlineData("application/json", null)]
    [InlineData("*/*", "XMLHttpRequest")]
    public async Task JsonAndAjaxRequestsReturnLockedWithoutSettingIntendedUrl(string accept, string? ajax)
    {
        await using var fixture = new Fixture(); await fixture.Start();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/sensitive"); request.Headers.TryAddWithoutValidation("Accept", accept);
        if (ajax is not null) request.Headers.Add("X-Requested-With", ajax);
        using var response = await fixture.Client.SendAsync(request);
        Assert.Equal((HttpStatusCode)423, response.StatusCode); Assert.Null(response.Headers.Location);
        Assert.Equal("{\"message\":\"Password confirmation required.\"}", await response.Content.ReadAsStringAsync());
        Assert.Equal("none", await fixture.Client.GetStringAsync("/intended")); Assert.Equal(0, fixture.Calls);
    }
    [Fact]
    public async Task ExplicitHtmlRedirectsAndPostUsesReferrerAsIntendedDestination()
    {
        await using var fixture = new Fixture(); await fixture.Start();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/sensitive"); request.Headers.Accept.ParseAdd("text/html");
        request.Headers.Referrer = new Uri(fixture.Client.BaseAddress!, "/previous");
        using var response = await fixture.Client.SendAsync(request); Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal(request.Headers.Referrer.AbsoluteUri, await fixture.Client.GetStringAsync("/intended"));
    }
    [Fact]
    public async Task PerEndpointTimeoutAndRouteOverrideConfiguredDefault()
    {
        await using var fixture = new Fixture(TimeSpan.FromSeconds(1)); await fixture.Start();
        using var confirm = await fixture.Client.PostAsync("/confirm", null); fixture.Clock.Now += TimeSpan.FromSeconds(2);
        using var configured = await fixture.Client.GetAsync("/sensitive"); Assert.Equal(HttpStatusCode.Found, configured.StatusCode);
        Assert.Equal("protected", await fixture.Client.GetStringAsync("/custom"));
        fixture.Clock.Now += TimeSpan.FromSeconds(9); using var custom = await fixture.Client.GetAsync("/custom");
        Assert.Equal("/custom-confirm", custom.Headers.Location!.OriginalString);
    }
    [Fact]
    public async Task ConfirmationCanBeRenewedAfterExpiry()
    {
        await using var fixture = new Fixture(); await fixture.Start();
        using var first = await fixture.Client.PostAsync("/confirm", null); fixture.Clock.Now += TimeSpan.FromHours(4);
        using var expired = await fixture.Client.GetAsync("/sensitive"); Assert.Equal(HttpStatusCode.Found, expired.StatusCode);
        using var renewed = await fixture.Client.PostAsync("/confirm", null);
        Assert.Equal("protected", await fixture.Client.GetStringAsync("/sensitive"));
    }
}
