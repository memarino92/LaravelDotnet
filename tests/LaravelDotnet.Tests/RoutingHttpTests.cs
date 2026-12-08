using System.Net;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

public class RoutingHttpTests
{
    [Fact]
    public async Task DispatchesThroughKestrelWithLaravelBindingMetadata()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        app.MapLaravelGet("posts/{post:slug?}", (HttpContext context, string? post) =>
        {
            var route = context.GetEndpoint()!.Metadata.GetRequiredMetadata<RouteUri>();
            return $"{route.BindingFields["post"]}={post ?? "index"}";
        });
        await app.StartAsync();

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        Assert.Equal("slug=hello-world", await client.GetStringAsync("/posts/hello-world"));
        Assert.Equal("slug=index", await client.GetStringAsync("/posts"));

        using var head = new HttpRequestMessage(HttpMethod.Head, "/posts/hello-world");
        using var headResponse = await client.SendAsync(head);
        Assert.Equal(HttpStatusCode.OK, headResponse.StatusCode);
        Assert.Empty(await headResponse.Content.ReadAsByteArrayAsync());

        using var missing = await client.GetAsync("/posts/hello/world");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var post = await client.PostAsync("/posts/hello-world", null);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, post.StatusCode);
    }
}
