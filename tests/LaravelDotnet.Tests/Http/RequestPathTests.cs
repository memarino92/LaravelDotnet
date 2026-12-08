using System.Net.Http.Json;
using LaravelDotnet.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Http;

// HttpRequestTest::testPathMethod, testDecodedPathMethod, segmentProvider, segmentsProvider and testIsMethod.
public class RequestPathTests
{
    [Theory]
    [InlineData("", "/", "default", "")]
    [InlineData("/foo/bar//baz", "foo/bar//baz", "bar", "foo|bar|baz")]
    [InlineData("/foo/0/bar/", "foo/0/bar", "0", "foo|0|bar")]
    public void UsesOneBasedNonEmptySegments(string path, string expected, string second, string joined)
    {
        var request = new DefaultHttpContext().Request;
        request.Path = path;
        Assert.Equal(expected, request.LaravelPath());
        Assert.Equal(second, request.Segment(2, "default"));
        Assert.Null(request.Segment(0));
        Assert.Equal(joined, string.Join('|', request.Segments()));
        Assert.True(request.PathIs("foo*", "/"));
        Assert.False(request.PathIs("bar*"));
    }

    [Fact]
    public async Task MountedRequestsDecodeOnceAndExcludeTheQuery()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.UsePathBase("/mounted");
        app.Run(async context =>
        {
            var request = context.Request;
            await context.Response.WriteAsJsonAsync(new[] { request.LaravelPath(), request.DecodedPath(),
                string.Join('|', request.Segments()), request.PathIs("*bar+x").ToString() });
        });
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var parts = await client.GetFromJsonAsync<string[]>("/mounted/foo%20a/%252F/%2Fbar+x?extra=value");
        Assert.NotNull(parts);
        Assert.Equal(["foo%20a/%252F/%2Fbar+x", "foo a/%2F//bar+x", "foo a|%2F|bar+x", "True"], parts);
    }
}
