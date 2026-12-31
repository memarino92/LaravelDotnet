using System.Net;
using System.Text.Json;
using LaravelDotnet.Http;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Xunit;

namespace LaravelDotnet.Tests.Http;

public sealed class RequestFingerprintTests
{
    public static IEnumerable<object[]> Cases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "request-fingerprints.json")));
        var index = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
    }
    [Theory, MemberData(nameof(Cases))]
    public void FingerprintsMatchPinnedLaravel(int index, string json)
    {
        Assert.True(index >= 0); using var row = JsonDocument.Parse(json);
        foreach (var step in row.RootElement.GetProperty("events").EnumerateArray())
        {
            var context = new DefaultHttpContext();
            context.Connection.RemoteIpAddress = step.GetProperty("ip").GetString() is { } ip ? IPAddress.Parse(ip) : null;
            if (step.GetProperty("methods").ValueKind != JsonValueKind.Null)
            {
                var metadata = new List<object> { new HttpMethodMetadata(step.GetProperty("methods").EnumerateArray().Select(method => method.GetString()!).ToArray()) };
                if (step.GetProperty("domain").GetString() is { } domain) metadata.Add(new HostAttribute(domain));
                var pattern = RoutePatternFactory.Pattern(step.GetProperty("uri").GetString()!, Array.Empty<RoutePatternPathSegment>());
                context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, pattern, 0, new EndpointMetadataCollection(metadata), "native route"));
            }
            if (step.TryGetProperty("error", out var error))
            {
                Assert.Equal("RuntimeException", error.GetString());
                Assert.Equal(step.GetProperty("message").GetString(), Assert.Throws<InvalidOperationException>(() => context.Request.Fingerprint()).Message);
            }
            else Assert.Equal(step.GetProperty("result").GetString(), context.Request.Fingerprint());
        }
    }
    [Fact]
    public async Task SelectedEndpointsKeepRouteIdentityAcrossMountPathsAndParameterValues()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "request-fingerprints.json")));
        var expected = fixture.RootElement.GetProperty("cases").EnumerateArray().Where(row => row.GetProperty("source").GetString() == "grouped-endpoint")
            .Select(row => row.GetProperty("events")[0]).ToDictionary(row => row.GetProperty("methods")[0].GetString()!, row => row.GetProperty("result").GetString()!);
        var builder = WebApplication.CreateBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build(); app.UsePathBase("/mount"); app.UseRouting();
        var group = app.MapGroup("/api");
        group.MapLaravelGet("/posts/{post:slug?}", (HttpRequest request, string? post) => request.Fingerprint()).RequireHost("127.0.0.1");
        group.MapLaravelPost("/posts/{post:slug?}", (HttpRequest request, string? post) => request.Fingerprint()).RequireHost("127.0.0.1");
        await app.StartAsync(); using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        Assert.Equal(expected["GET"], await client.GetStringAsync("/mount/api/posts/first?draft=1"));
        Assert.Equal(expected["GET"], await client.GetStringAsync("/mount/api/posts/second"));
        using var response = await client.PostAsync("/mount/api/posts/first", null);
        Assert.Equal(expected["POST"], await response.Content.ReadAsStringAsync());
        Assert.NotEqual(expected["GET"], expected["POST"]);
    }

    [Theory]
    [InlineData("EXAMPLE.COM:8443", "other.example.com", "example.com", "example.com")]
    [InlineData("api.example.com:8080", "api.example.com:9090", "api.example.com:8080", "api.example.com:8080")]
    [InlineData("sub.example.com:80", "other.example.com", "*.example.com", "*.example.com")]
    [InlineData("example.com:8080", "other.example.com", "example.com:*", "example.com:*")]
    [InlineData("unmatched.example", "example.com", "other.example.com", "example.com")]
    [InlineData("[::1]:8080", "other.example.com", "[::1]:8080", "[::1]:8080")]
    public void MultipleHostEndpointsUseTheFirstMatchingDomain(string host, string first, string second, string domain)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "request-fingerprints.json")));
        var expected = fixture.RootElement.GetProperty("cases").EnumerateArray().SelectMany(row => row.GetProperty("events").EnumerateArray())
            .First(row => row.GetProperty("domain").GetString() == domain && row.GetProperty("uri").GetString() == "foo/bar/{id}" && row.GetProperty("ip").GetString() == "127.0.0.1" && row.GetProperty("methods").GetArrayLength() == 2 && row.GetProperty("methods")[0].GetString() == "GET");
        var context = new DefaultHttpContext(); context.Request.Host = new HostString(host); context.Connection.RemoteIpAddress = IPAddress.Loopback;
        context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Parse("foo/bar/{id}"), 0,
            new EndpointMetadataCollection(new HttpMethodMetadata(new[] { "GET", "HEAD" }), new HostAttribute(first, second)), "multiple hosts"));
        Assert.Equal(expected.GetProperty("result").GetString(), context.Request.Fingerprint());
    }
    [Fact]
    public void EndpointWithoutMethodOrRawPatternMetadataUsesEmptyMethodsAndRootUri()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "request-fingerprints.json")));
        var expected = fixture.RootElement.GetProperty("cases").EnumerateArray().Single(row => row.GetProperty("source").GetString() == "empty-method-metadata").GetProperty("events")[0].GetProperty("result").GetString();
        var context = new DefaultHttpContext(); context.Connection.RemoteIpAddress = IPAddress.Loopback;
        context.SetEndpoint(new RouteEndpoint(_ => Task.CompletedTask, RoutePatternFactory.Pattern(Array.Empty<RoutePatternPathSegment>()), 0, EndpointMetadataCollection.Empty, "root"));
        Assert.Equal(expected, context.Request.Fingerprint());
    }

}
