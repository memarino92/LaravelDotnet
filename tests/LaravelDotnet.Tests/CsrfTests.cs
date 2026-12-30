using System.Net;
using LaravelDotnet.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

public sealed class CsrfTests
{
    [Fact]
    public async Task RequiresMatchingAntiforgeryCookieAndRequestToken()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddLaravelCsrf();
        await using var app = builder.Build();
        app.MapGet("/token", (HttpContext context) => context.CsrfToken());
        var calls = 0;
        app.MapPost("/submit", () => { calls++; return "accepted"; }).WithCsrfProtection();
        await app.StartAsync();
        using var handler = new HttpClientHandler { CookieContainer = new CookieContainer() };
        using var client = new HttpClient(handler) { BaseAddress = new Uri(app.Urls.Single()) };
        using (var missing = await client.PostAsync("/submit", null))
            Assert.Equal(419, (int)missing.StatusCode);
        var token = await client.GetStringAsync("/token");
        Assert.NotNull(handler.CookieContainer.GetCookies(client.BaseAddress)["XSRF-TOKEN"]);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/submit");
        request.Headers.Add("X-CSRF-TOKEN", token);
        using var valid = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        using var form = new FormUrlEncodedContent(new Dictionary<string, string> { ["_token"] = token });
        using var formResponse = await client.PostAsync("/submit", form);
        Assert.Equal(HttpStatusCode.OK, formResponse.StatusCode);
        using var xsrfRequest = new HttpRequestMessage(HttpMethod.Post, "/submit");
        xsrfRequest.Headers.Add("X-XSRF-TOKEN", Uri.EscapeDataString(token));
        using var xsrfResponse = await client.SendAsync(xsrfRequest);
        Assert.Equal(HttpStatusCode.OK, xsrfResponse.StatusCode);
        using var invalidRequest = new HttpRequestMessage(HttpMethod.Post, "/submit");
        invalidRequest.Headers.Add("X-CSRF-TOKEN", "invalid");
        using var invalid = await client.SendAsync(invalidRequest);
        Assert.Equal(419, (int)invalid.StatusCode);
        Assert.Equal(3, calls);
    }
}
