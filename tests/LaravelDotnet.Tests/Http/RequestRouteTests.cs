using LaravelDotnet.Http;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using System.Net.Http.Json;
using Xunit;

namespace LaravelDotnet.Tests.Http;

public class RequestRouteTests
{
    [Fact]
    public async Task ReadsMatchedParametersAndDefaultsForOmittedSegments()
    {
        Assert.Null(new DefaultHttpContext().Request.RouteParameter("required", "default"));

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.MapLaravelGet("/foo/{required}/{optional?}", (HttpRequest request) => new object?[]
        {
            request.RouteParameter("required"), request.RouteParameter("required", "default"),
            request.RouteParameter("optional"), request.RouteParameter("optional", "default")
        });
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        Assert.Equal(new string?[] { "bar", "bar", null, "default" },
            await client.GetFromJsonAsync<string?[]>("/foo/bar?optional=query"));
        Assert.Equal(new[] { "bar", "bar", "baz", "baz" },
            await client.GetFromJsonAsync<string?[]>("/foo/bar/baz"));
    }
}
