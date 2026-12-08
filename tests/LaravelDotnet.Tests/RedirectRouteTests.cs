using System.Net;
using System.Text.Json;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Xunit;

namespace LaravelDotnet.Tests;

public class RedirectRouteTests
{
    public static IEnumerable<object[]> ProviderRows()
    {
        using var data = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "redirect-routes.json")));
        foreach (var row in data.RootElement.EnumerateObject())
            yield return row.Value.EnumerateArray().Select(v => (object)v.GetString()!).ToArray();
    }

    [Theory]
    [MemberData(nameof(ProviderRows))]
    public async Task RedirectRoutesBindOnlyDestinationParameters(string source, string destination, string uri, string expected)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.MapLaravelPermanentRedirect(source, destination);
        await app.StartAsync();
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(app.Urls.Single()) };
        using var response = await client.GetAsync(uri);
        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        // Laravel's assertRedirect compares normalized URLs. The controller preserves a relative destination.
        Assert.Equal(destination.StartsWith('/') ? expected : expected.TrimStart('/'), location);
        Assert.Contains("Redirecting to", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task NonGetRequestsCanRedirectAndLiteralDestinationsKeepTheirQuery()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.MapLaravelRedirect("from/{user}", "/members/{user}/overview");
        app.MapLaravelRedirect("moved", "/search?q=one&lang=en#top", 308);
        await app.StartAsync();
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = new Uri(app.Urls.Single()) };
        using var post = await client.PostAsync("/from/1?discard=yes", null);
        Assert.Equal(HttpStatusCode.Found, post.StatusCode);
        Assert.Equal("/members/1/overview", post.Headers.Location!.OriginalString);
        using var moved = await client.GetAsync("/moved");
        Assert.Equal(HttpStatusCode.PermanentRedirect, moved.StatusCode);
        Assert.Equal("/search?q=one&lang=en#top", moved.Headers.Location!.OriginalString);
        Assert.Contains("one&amp;lang", await moved.Content.ReadAsStringAsync());
    }
}
