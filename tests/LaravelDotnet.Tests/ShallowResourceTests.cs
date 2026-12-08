using System.Net;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

public class ShallowResourceTests
{
    // RoutingRouteTest::testShallowResourceRouting.
    [Fact]
    public async Task CollectionRoutesKeepParentsAndMemberRoutesUseOnlyTheChild()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        Func<HttpContext, string> current = ctx => ctx.GetRouteMetadata("prefix") + ctx.CurrentRouteName();
        var actions = new ResourceActions(current, current, current, current, current, current, current) { Shallow = true };
        app.MapLaravelResource("admin/foo.bar", actions)
            .WithRouteMetadata(new Dictionary<string, object?> { ["prefix"] = "matched " });
        app.MapLaravelApiResource("foo.bar.baz", actions);
        app.MapLaravelSingleton("people.avatar", actions, SingletonMode.Creatable);
        app.MapLaravelGet("/link", (HttpContext ctx, string name) => ctx.RouteUrl(name,
            name == "foo.bar.index" ? new { foo = "a" } : (object)new { bar = "b" }, absolute: false));
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        foreach (var (method, path, name) in new[]
        {
            (HttpMethod.Get, "/admin/foo/a/bar", "foo.bar.index"), (HttpMethod.Get, "/admin/foo/a/bar/create", "foo.bar.create"),
            (HttpMethod.Post, "/admin/foo/a/bar", "foo.bar.store"), (HttpMethod.Get, "/admin/bar/b", "bar.show"),
            (HttpMethod.Get, "/admin/bar/b/edit", "bar.edit"), (HttpMethod.Put, "/admin/bar/b", "bar.update"),
            (HttpMethod.Patch, "/admin/bar/b", "bar.update"), (HttpMethod.Delete, "/admin/bar/b", "bar.destroy")
        })
        {
            using var request = new HttpRequestMessage(method, path);
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("matched " + name, await response.Content.ReadAsStringAsync());
        }
        Assert.Equal("/admin/foo/a/bar", await client.GetStringAsync("/link?name=foo.bar.index"));
        Assert.Equal("/admin/bar/b", await client.GetStringAsync("/link?name=bar.show"));
        Assert.Equal("foo.bar.baz.index", await client.GetStringAsync("/foo/a/bar/b/baz"));
        Assert.Equal("baz.show", await client.GetStringAsync("/baz/c"));
        Assert.Equal("people.avatar.show", await client.GetStringAsync("/people/p/avatar"));
        Assert.Equal("avatar.edit", await client.GetStringAsync("/avatar/edit"));
        using var deepMember = await client.GetAsync("/admin/foo/a/bar/b");
        Assert.Equal(HttpStatusCode.NotFound, deepMember.StatusCode);
    }
}
