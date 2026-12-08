using System.Net;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests;

public class InboundModelTests
{
    public sealed record Post(string Id, string Slug) : IUrlRoutable
    {
        public object GetRouteKey(string? bindingField = null) => bindingField == "slug" ? Slug : Id;
    }

    private sealed class Posts : IRouteModelResolver<Post>
    {
        private static readonly Post Published = new("42", "first-post");

        public ValueTask<Post?> ResolveAsync(string key, string? bindingField, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(key.Equals(Published.GetRouteKey(bindingField)) ? Published : null);
        }
    }

    // RoutingRouteTest::testModelBinding, testModelBindingWithNullReturn and testModelBindingWithCustomNullReturn.
    [Fact]
    public async Task ResolvesDefaultAndCustomFieldsAndShortCircuitsMissingModels()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddScoped<IRouteModelResolver<Post>, Posts>();
        await using var app = builder.Build();
        app.MapLaravelGet("/by-id/{post}", (RouteModel<Post> post, HttpContext context) =>
            context.RouteUrl("by.slug", post.Value, false));
        app.MapLaravelGet("/by-slug/{blog_post:slug}", (RouteModel<Post> blogPost) => blogPost.Value.Id)
            .WithName("by.slug");
        app.MapLaravelGet("/optional/{post?}", (RouteModel<Post>? post) => post?.Value.Slug ?? "index");
        app.MapLaravelGet("/custom/{post}", (RouteModel<Post> post) => post.Value.Slug)
            .WhenModelMissing(_ => Results.Text("missing", statusCode: StatusCodes.Status410Gone));
        await app.StartAsync();

        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        var link = await client.GetStringAsync("/by-id/42");
        Assert.Equal("/by-slug/first-post", link);
        Assert.Equal("42", await client.GetStringAsync(link));
        Assert.Equal("index", await client.GetStringAsync("/optional"));
        Assert.Equal("first-post", await client.GetStringAsync("/optional/42"));
        using var missing = await client.GetAsync("/optional/unknown");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        using var wrongField = await client.GetAsync("/by-slug/42");
        Assert.Equal(HttpStatusCode.NotFound, wrongField.StatusCode);
        using var custom = await client.GetAsync("/custom/unknown");
        Assert.Equal(HttpStatusCode.Gone, custom.StatusCode);
        Assert.Equal("missing", await custom.Content.ReadAsStringAsync());
    }
}
