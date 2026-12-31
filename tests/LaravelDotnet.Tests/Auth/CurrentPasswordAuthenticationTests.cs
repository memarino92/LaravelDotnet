using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using LaravelDotnet.Auth;
using LaravelDotnet.Http;
using LaravelDotnet.Routing;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using AuthenticationManager = LaravelDotnet.Auth.AuthenticationManager;
using Xunit;

namespace LaravelDotnet.Tests.Auth;

public sealed class CurrentPasswordAuthenticationTests
{
    private sealed record Check(string Scheme, string? Id, string Password, Guid Instance);
    private sealed class PasswordProvider(string scheme, ConcurrentQueue<Check> checks) : IUserPasswordVerifier
    {
        private readonly Guid instance = Guid.NewGuid();
        public async Task<bool> VerifyPasswordAsync(ClaimsPrincipal principal, string password, CancellationToken cancellationToken)
        {
            await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); Assert.True(cancellationToken.CanBeCanceled);
            checks.Enqueue(new(scheme, principal.FindFirstValue(ClaimTypes.NameIdentifier), password, instance));
            return password == "correct";
        }
    }

    [Fact]
    public async Task ConfiguredDefaultProviderWorksWithoutSchemeServicesAndSkipsUnsupportedNativeValues()
    {
        var checks = new ConcurrentQueue<Check>(); var services = new ServiceCollection();
        services.AddLaravelCurrentPasswordValidation(); services.AddScoped<IUserPasswordVerifier>(_ => new PasswordProvider("default", checks));
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true }); using var scope = provider.CreateScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext = context;
        var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "current")], "manual"));
        scope.ServiceProvider.GetRequiredService<AuthenticationManager>().Guard().SetUser(principal);
        using var cancellation = new CancellationTokenSource(); var verifier = scope.ServiceProvider.GetRequiredService<ICurrentPasswordVerifier>();
        Assert.True(await verifier.VerifyAsync("correct", null, cancellation.Token));
        Assert.False(await verifier.VerifyAsync(new[] { "correct" }, null, cancellation.Token));
        Assert.Single(checks); Assert.Same(principal, context.User);
    }

    [Fact]
    public async Task RequestScopesSelectDefaultNamedAndSwitchedGuardsWithoutReplacingTheRequestUser()
    {
        var checks = new ConcurrentQueue<Check>();
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddAuthentication("web").AddCookie("web", options => options.Cookie.Name = "web").AddCookie("api", options => options.Cookie.Name = "api");
        builder.Services.AddLaravelCurrentPasswordValidation();
        builder.Services.AddKeyedScoped<IUserPasswordVerifier>("web", (_, _) => new PasswordProvider("web", checks));
        builder.Services.AddKeyedScoped<IUserPasswordVerifier>("api", (_, _) => new PasswordProvider("api", checks));
        builder.Services.AddScoped<IUserPasswordVerifier>(_ => throw new InvalidOperationException("Keyed providers must take precedence."));
        await using var app = builder.Build(); app.UseAuthentication();
        app.Use(async (context, next) => { if (context.Request.Headers["use-api"] == "true") context.RequestServices.GetRequiredService<AuthenticationManager>().ShouldUse("api"); await next(); });
        app.MapLaravelPost("/login/{scheme}/{id}", async (string scheme, string id, HttpContext context) =>
        { await context.SignInAsync(scheme, new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, id)], scheme))); return Results.NoContent(); });
        app.MapLaravelPost("/check", (JsonElement input, HttpContext context) => Results.Text(context.User.FindFirstValue(ClaimTypes.NameIdentifier)))
            .WithJsonValidation(new Dictionary<string, string> { ["password"] = "current_password" });
        app.MapLaravelPost("/check-api", (JsonElement input, HttpContext context) => Results.Text(context.User.FindFirstValue(ClaimTypes.NameIdentifier)))
            .WithJsonValidation(new Dictionary<string, object?> { ["password"] = Rule.CurrentPassword().Guard("api") });
        app.MapLaravelPost("/check-form", async (HttpContext context) =>
        {
            var input = await context.Request.ReadLaravelInputAsync(context.RequestAborted);
            using var reader = new StreamReader(Assert.IsAssignableFrom<IFormFile>(input.File("document")).OpenReadStream()); return Results.Text(await reader.ReadToEndAsync(context.RequestAborted));
        }).WithFileValidation(new Dictionary<string, object[]> { ["password"] = [Rule.CurrentPassword().Guard("api")], ["document"] = ["required", "file"] });
        await app.StartAsync(); using var client = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer() }) { BaseAddress = new Uri(app.Urls.Single()) };
        using var guest = await client.PostAsJsonAsync("/check", new { password = "correct" }); Assert.Equal(HttpStatusCode.UnprocessableEntity, guest.StatusCode); Assert.Empty(checks);
        using var webLogin = await client.PostAsync("/login/web/web-user", null); Assert.Equal(HttpStatusCode.NoContent, webLogin.StatusCode);
        using var correct = await client.PostAsJsonAsync("/check", new { password = "correct" }); Assert.Equal(HttpStatusCode.OK, correct.StatusCode); Assert.Equal("web-user", await correct.Content.ReadAsStringAsync());
        using var wrong = await client.PostAsJsonAsync("/check", new { password = "wrong" }); Assert.Equal(HttpStatusCode.UnprocessableEntity, wrong.StatusCode);
        Assert.Equal(new[] { "The password is incorrect." }, (await wrong.Content.ReadFromJsonAsync<ValidationErrorResponse>())!.Errors["password"]);
        using var missingApi = await client.PostAsJsonAsync("/check-api", new { password = "correct" }); Assert.Equal(HttpStatusCode.UnprocessableEntity, missingApi.StatusCode); Assert.Equal(2, checks.Count);
        using var apiLogin = await client.PostAsync("/login/api/api-user", null); Assert.Equal(HttpStatusCode.NoContent, apiLogin.StatusCode);
        using var api = await client.PostAsJsonAsync("/check-api", new { password = "correct" }); Assert.Equal(HttpStatusCode.OK, api.StatusCode); Assert.Equal("web-user", await api.Content.ReadAsStringAsync());
        using var switchedRequest = new HttpRequestMessage(HttpMethod.Post, "/check") { Content = JsonContent.Create(new { password = "correct" }) }; switchedRequest.Headers.Add("use-api", "true");
        using var switched = await client.SendAsync(switchedRequest); Assert.Equal(HttpStatusCode.OK, switched.StatusCode); Assert.Equal("web-user", await switched.Content.ReadAsStringAsync());
        using var form = new MultipartFormDataContent(); form.Add(new StringContent("correct"), "password"); form.Add(new StringContent("original"), "document", "note.txt");
        using var uploaded = await client.PostAsync("/check-form", form); Assert.Equal(HttpStatusCode.OK, uploaded.StatusCode); Assert.Equal("original", await uploaded.Content.ReadAsStringAsync());
        Assert.Equal(new[] { "web", "web", "api", "api", "api" }, checks.Select(check => check.Scheme));
        Assert.Equal(new[] { "web-user", "web-user", "api-user", "api-user", "api-user" }, checks.Select(check => check.Id));
        Assert.Equal(5, checks.Select(check => check.Instance).Distinct().Count());
        await app.StopAsync();
    }
}
