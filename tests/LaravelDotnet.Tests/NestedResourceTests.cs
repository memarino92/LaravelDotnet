using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests;

public class NestedResourceTests
{
    // RouteSingletonTest::testNestedSingleton and testNestedSingletonParameter.
    [Fact]
    public async Task NestedMembersRetainRouteNamesAndIndividualBindingFields()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddScoped<IRouteModelResolver<Member>, Resolver>();
        await using var app = builder.Build();
        var videos = app.MapLaravelResourceGroup("videos", "video:slug");
        videos.MapLaravelSingleton("thumbnail", new(
            Show: (RouteModel<Member> video) => video.Value.Key,
            Edit: (string video) => "edit " + video, Update: (string video) => "update " + video));
        var clips = videos.MapLaravelResourceGroup("clips", "clip:code");
        clips.MapLaravelResource("frames", "frame:number", new(
            Show: (RouteModel<Member> video, RouteModel<Member> clip, RouteModel<Member> frame) =>
                $"{video.Value.Key}/{clip.Value.Key}/{frame.Value.Key}"));
        app.MapLaravelGet("/link", (HttpContext ctx) => ctx.RouteUrl("videos.clips.frames.show",
            new { video = new Member("a"), clip = new Member("b"), frame = new Member("c") }, absolute: false));
        app.MapLaravelGet("/thumbnail-link", (HttpContext ctx) => ctx.RouteUrl("videos.thumbnail.show",
            new Member("123"), absolute: false));
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        Assert.Equal("/videos/slug-123/thumbnail", await client.GetStringAsync("/thumbnail-link"));
        Assert.Equal("slug:123", await client.GetStringAsync("/videos/123/thumbnail"));
        Assert.Equal("edit 123", await client.GetStringAsync("/videos/123/thumbnail/edit"));
        foreach (var method in new[] { HttpMethod.Put, HttpMethod.Patch })
        {
            using var request = new HttpRequestMessage(method, "/videos/123/thumbnail");
            using var response = await client.SendAsync(request);
            Assert.Equal("update 123", await response.Content.ReadAsStringAsync());
        }
        var link = await client.GetStringAsync("/link");
        Assert.Equal("/videos/slug-a/clips/code-b/frames/number-c", link);
        Assert.Equal("slug:slug-a/code:code-b/number:number-c", await client.GetStringAsync(link));
    }

    private sealed record Member(string Key) : IUrlRoutable
    {
        public object GetRouteKey(string? bindingField = null) => bindingField + "-" + Key;
    }

    private sealed class Resolver : IRouteModelResolver<Member>
    {
        public ValueTask<Member?> ResolveAsync(string key, string? bindingField, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Member?>(new Member(bindingField + ":" + key));
    }
}
