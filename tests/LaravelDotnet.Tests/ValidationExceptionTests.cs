using System.Net;
using System.Text.Json;
using LaravelDotnet.Http;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests;

// ValidationExceptionTest summary/metadata cases and Handler validation response branches.
public sealed class ValidationExceptionTests
{
    [Theory]
    [InlineData(0, "The given data was invalid.")]
    [InlineData(1, "First")]
    [InlineData(2, "First (and 1 more error)")]
    [InlineData(3, "First (and 2 more errors)")]
    public void SummarizesMessagesLikeLaravel(int count, string expected)
    {
        var messages = new MessageBag(); if (count > 0) messages.Add("name", "First");
        for (var i = 1; i < count; i++) messages.Add("name", "More " + i);
        var exception = new ValidationException(messages); Assert.Equal(expected, exception.Message); Assert.Equal(422, exception.Status);
        Assert.Equal(count, exception.Errors.Values.Sum(values => values.Length));
    }
    [Fact]
    public void ErrorsAreSnapshotsAndFluentMetadataReturnsSameException()
    {
        var messages = new MessageBag().Add("name", "Required"); var exception = new ValidationException(messages);
        messages.Add("name", "Later"); exception.Errors["name"][0] = "Mutated";
        Assert.Equal(new[] { "Required" }, exception.Errors["name"]);
        Assert.Same(exception, exception.WithStatus(409).WithErrorBag("profile").WithRedirectTo("/edit"));
        Assert.Equal(409, exception.Status); Assert.Equal("profile", exception.ErrorBag); Assert.Equal("/edit", exception.RedirectTo);
        Assert.Equal("Required", ValidationException.WithMessages(new Dictionary<string, string> { ["name"] = "Required" }).Message);
    }
    [Fact]
    public void ValidatorCanThrowWithoutChangingMessageBagValidationApi()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["name"] = "required|string" });
        using var invalid = JsonDocument.Parse("{}"); using var valid = JsonDocument.Parse("{\"name\":\"Valid\"}");
        var error = Assert.Throws<ValidationException>(() => validator.ValidateOrThrow(invalid.RootElement));
        Assert.Contains("name", error.Errors.Keys); Assert.Equal(validator.Validate(invalid.RootElement).First(), error.Message);
        validator.ValidateOrThrow(valid.RootElement);
    }
    private sealed class Fixture : IAsyncDisposable
    {
        public WebApplication App { get; }
        public HttpClient Client { get; private set; } = null!;
        public Fixture(bool session = true)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" }); builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Services.AddLaravelExceptionHandling(options => options.DontFlash.Add("secret"));
            if (session) { builder.Services.AddDistributedMemoryCache(); builder.Services.AddSession(); }
            App = builder.Build(); if (session) App.UseLaravelSession(); App.UseExceptionHandler();
            App.MapPost("/form", () => Fail());
            App.MapGet("/status", () => Fail(status: 409));
            App.MapGet("/override", () => Custom());
            if (session) App.MapGet("/read", (HttpContext context, string? bag) => new
            {
                Errors = context.LaravelSession().GetErrors(bag ?? "profile").ToDictionary(),
                OldInput = context.LaravelSession().GetOldInput<Dictionary<string, JsonElement>>()
            });
        }
        public async Task Start()
        {
            await App.StartAsync(); Client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, CookieContainer = new CookieContainer() })
            { BaseAddress = new Uri(App.Urls.Single()) };
        }
        public async ValueTask DisposeAsync() { Client?.Dispose(); await App.DisposeAsync(); }
    }
    private static IResult Fail(int status = 422) => throw ValidationException.WithMessages(new Dictionary<string, string[]> { ["name"] = ["Name required", "Name invalid"] })
        .WithStatus(status).WithErrorBag("profile").WithRedirectTo("/edit");
    private static IResult Custom() => throw new ValidationException(new MessageBag().Add("name", "Required"), Results.Text("custom", statusCode: 409));
    [Fact]
    public async Task JsonValidationUsesMessageErrorsAndConfiguredStatus()
    {
        await using var fixture = new Fixture(); await fixture.Start(); fixture.Client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
        using var response = await fixture.Client.GetAsync("/status"); Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Name required (and 1 more error)", json.RootElement.GetProperty("message").GetString());
        Assert.Equal(2, json.RootElement.GetProperty("errors").GetProperty("name").GetArrayLength());
        Assert.Null(response.Headers.Location);
    }
    [Fact]
    public async Task HtmlValidationFlashesNamedErrorsAndOldInputExceptSecretsForOneRequest()
    {
        await using var fixture = new Fixture(); await fixture.Start();
        using var response = await fixture.Client.PostAsync("/form", new FormUrlEncodedContent(new Dictionary<string, string>
        { ["name"] = "typed", ["password"] = "private", ["password_confirmation"] = "private", ["current_password"] = "private", ["secret"] = "private" }));
        Assert.Equal(HttpStatusCode.Found, response.StatusCode); Assert.Equal("/edit", response.Headers.Location!.OriginalString);
        using var first = JsonDocument.Parse(await fixture.Client.GetStringAsync("/read"));
        Assert.Equal(2, first.RootElement.GetProperty("errors").GetProperty("name").GetArrayLength());
        var input = first.RootElement.GetProperty("oldInput"); Assert.Equal("typed", input.GetProperty("name").GetString());
        Assert.Equal(new[] { "name" }, input.EnumerateObject().Select(property => property.Name));
        using var second = JsonDocument.Parse(await fixture.Client.GetStringAsync("/read"));
        Assert.Empty(second.RootElement.GetProperty("errors").EnumerateObject()); Assert.Equal(JsonValueKind.Null, second.RootElement.GetProperty("oldInput").ValueKind);
    }
    [Fact]
    public async Task RequestErrorBagOverridesExceptionBag()
    {
        await using var fixture = new Fixture(); await fixture.Start();
        using var response = await fixture.Client.PostAsync("/form", new FormUrlEncodedContent(new Dictionary<string, string> { ["_error_bag"] = "alternate" }));
        using var read = JsonDocument.Parse(await fixture.Client.GetStringAsync("/read?bag=alternate"));
        Assert.True(read.RootElement.GetProperty("errors").TryGetProperty("name", out _));
    }
    [Fact]
    public async Task ExplicitResponseOverridesValidationRendering()
    {
        await using var fixture = new Fixture(); await fixture.Start();
        using var response = await fixture.Client.GetAsync("/override"); Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("custom", await response.Content.ReadAsStringAsync());
    }
    [Fact]
    public async Task WithoutSessionsHtmlRequestsReceiveValidationJsonFallback()
    {
        await using var fixture = new Fixture(session: false); await fixture.Start();
        using var response = await fixture.Client.GetAsync("/status"); Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("Name required", await response.Content.ReadAsStringAsync());
    }
}
