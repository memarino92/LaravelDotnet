using System.Net;
using System.Text.Json;
using LaravelDotnet.Auth;
using LaravelDotnet.Database;
using LaravelDotnet.Database.Eloquent;
using LaravelDotnet.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;
using AuthenticationManager = LaravelDotnet.Auth.AuthenticationManager;

namespace LaravelDotnet.Tests;

// Foundation Exceptions Handler not-found/authentication/authorization rendering behavior.
public sealed class ExceptionHandlingTests
{
    private sealed class Resource;
    private sealed class Fixture : IAsyncDisposable
    {
        public WebApplication App { get; }
        public HttpClient Client { get; private set; } = null!;
        public Fixture(bool session = true, bool login = true, bool redirects = true)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddLaravelExceptionHandling(options => { if (!redirects) options.LoginRoute = null; });
            builder.Services.AddAuthentication("web").AddRequestGuard("web", _ => null); builder.Services.AddLaravelAuthentication();
            if (session) { builder.Services.AddDistributedMemoryCache(); builder.Services.AddSession(); }
            App = builder.Build(); if (session) App.UseLaravelSession(); App.UseExceptionHandler(); App.UseAuthentication();
            App.MapGet("/auth", async (AuthenticationManager manager) => (await manager.Guard().AuthenticateAsync()).Identity!.Name);
            App.MapGet("/throw/{kind}", (string kind) => Throw(kind));
            if (login) App.MapGet("/login", () => "login").WithName("login");
            if (session) App.MapGet("/intended", (HttpContext context) => context.GetIntendedUrl() ?? "none");
        }
        public async Task Start()
        {
            await App.StartAsync(); Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new CookieContainer() })
            { BaseAddress = new Uri(App.Urls.Single()) };
        }
        public async ValueTask DisposeAsync() { Client?.Dispose(); await App.DisposeAsync(); }
    }
    private static IResult Throw(string kind) => throw kind switch
    {
        "denied" => new AuthorizationDeniedException(AuthorizationResponse.Deny("Owner required", "owner")),
        "hidden" => new AuthorizationDeniedException(AuthorizationResponse.DenyAsNotFound("Hidden")),
        "conflict" => new AuthorizationDeniedException(AuthorizationResponse.DenyWithStatus(409, "Conflict")),
        "model" => new ModelNotFoundException(typeof(Resource), [1]),
        "record" => new RecordNotFoundException(),
        "records" => new RecordsNotFoundException(),
        "bad" => new BadHttpRequestException("Bad input", 400),
        _ => new InvalidOperationException("private internal failure")
    };
    [Theory]
    [InlineData("denied", 403, "Owner required")]
    [InlineData("hidden", 404, "Hidden")]
    [InlineData("conflict", 409, "Conflict")]
    [InlineData("model", 404, "No query results for model")]
    [InlineData("record", 404, "Not found.")]
    [InlineData("records", 404, "Not found.")]
    [InlineData("bad", 400, "Bad input")]
    public async Task KnownExceptionsBecomeProblemResponses(string kind, int status, string detail)
    {
        await using var fixture = new Fixture(); await fixture.Start();
        using var response = await fixture.Client.GetAsync("/throw/" + kind); Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(status, json.RootElement.GetProperty("status").GetInt32()); Assert.Contains(detail, json.RootElement.GetProperty("detail").GetString());
    }
    [Fact]
    public async Task AuthenticationJsonFailureReturns401WithoutRedirectOrIntendedUrl()
    {
        await using var fixture = new Fixture(); await fixture.Start(); fixture.Client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        using var response = await fixture.Client.GetAsync("/auth"); Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(response.Headers.Location); Assert.Contains("Unauthenticated.", await response.Content.ReadAsStringAsync());
        Assert.Equal("none", await fixture.Client.GetStringAsync("/intended"));
    }
    [Fact]
    public async Task AuthenticationHtmlRedirectStoresOriginalRoutedUrlThroughExceptionPipeline()
    {
        await using var fixture = new Fixture(); await fixture.Start();
        using var response = await fixture.Client.GetAsync("/auth?tab=private"); Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/login", response.Headers.Location!.OriginalString);
        Assert.Equal(new Uri(fixture.Client.BaseAddress!, "/auth?tab=private").AbsoluteUri, await fixture.Client.GetStringAsync("/intended"));
    }
    [Fact]
    public async Task AuthenticationRedirectWorksWithoutSessionMiddleware()
    {
        await using var fixture = new Fixture(session: false); await fixture.Start();
        using var response = await fixture.Client.GetAsync("/auth"); Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/login", response.Headers.Location!.OriginalString);
    }
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task MissingOrDisabledLoginRedirectReturnsUnauthorized(bool login, bool redirects)
    {
        await using var fixture = new Fixture(login: login, redirects: redirects); await fixture.Start();
        using var response = await fixture.Client.GetAsync("/auth"); Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode); Assert.Null(response.Headers.Location);
    }
    [Fact]
    public async Task UnknownErrorsUseGenericFallbackWithoutLeakingExceptionMessage()
    {
        await using var fixture = new Fixture(); await fixture.Start(); fixture.Client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        using var response = await fixture.Client.GetAsync("/throw/unknown"); Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("private internal failure", await response.Content.ReadAsStringAsync());
    }
    [Fact]
    public async Task HandlerDeclinesUnknownErrorsAndHonorsCancellation()
    {
        var handler = new LaravelExceptionHandler(Options.Create(new LaravelExceptionHandlingOptions())); var context = new DefaultHttpContext();
        Assert.False(await handler.TryHandleAsync(context, new InvalidOperationException(), CancellationToken.None));
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => handler.TryHandleAsync(context, new RecordNotFoundException(), cancellation.Token).AsTask());
    }
}
