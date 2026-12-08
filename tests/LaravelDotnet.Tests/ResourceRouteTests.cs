using System.Net;
using System.Net.Http.Json;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests;

public class ResourceRouteTests
{
    // RouteRegistrarTest::testCanRegisterResource, testCanLimitMethodsOnRegisteredResource and API resource cases.
    [Fact]
    public async Task DispatchesResourceActionsAndGeneratesNamedMemberLinks()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var app = builder.Build();
        var actions = new ResourceActions(
            Index: () => "index", Create: () => "create", Store: () => "store",
            Show: (string user) => "show " + user, Edit: (string user) => "edit " + user,
            Update: (string user) => "update " + user,
            Destroy: (HttpContext ctx, string user) => ctx.GetRouteMetadata("action") + " " + user);
        app.MapLaravelResource("admin/users", "user:slug", actions)
            .WithRouteMetadata(new Dictionary<string, object?> { ["action"] = "delete" });
        app.MapGroup("/api").WithNamePrefix("api.").MapLaravelApiResource("users", "user", actions);
        app.MapLaravelResource("books", "book", new(Index: () => "books", Show: (string book) => book));
        app.MapLaravelGet("/link", (HttpContext ctx) => ctx.RouteUrl("users.show", new Member(), absolute: false));
        app.MapLaravelGet("/registered", (HttpContext ctx, string[] names) => ctx.HasNamedRoute(names));
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        Assert.Equal("index", await client.GetStringAsync("/admin/users"));
        Assert.Equal("create", await client.GetStringAsync("/admin/users/create"));
        Assert.Equal("show 1", await client.GetStringAsync("/admin/users/1"));
        Assert.Equal("edit 1", await client.GetStringAsync("/admin/users/1/edit"));
        Assert.Equal("/admin/users/taylor", await client.GetStringAsync("/link"));
        foreach (var (verb, path, expected) in new[]
        {
            (HttpMethod.Post, "/admin/users", "store"), (HttpMethod.Put, "/admin/users/1", "update 1"),
            (HttpMethod.Patch, "/admin/users/1", "update 1"), (HttpMethod.Delete, "/admin/users/1", "delete 1")
        })
        {
            using var request = new HttpRequestMessage(verb, path);
            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(expected, await response.Content.ReadAsStringAsync());
        }
        Assert.True(await client.GetFromJsonAsync<bool>("/registered?names=users.index&names=users.create&names=users.store&names=users.show&names=users.edit&names=users.update&names=users.destroy"));
        Assert.True(await client.GetFromJsonAsync<bool>("/registered?names=api.users.index&names=api.users.show&names=api.users.store&names=api.users.update&names=api.users.destroy"));
        Assert.False(await client.GetFromJsonAsync<bool>("/registered?names=api.users.create"));
        Assert.False(await client.GetFromJsonAsync<bool>("/registered?names=api.users.edit"));
        Assert.False(await client.GetFromJsonAsync<bool>("/registered?names=books.destroy"));
        Assert.True(await client.GetFromJsonAsync<bool>("/registered?names=books.index&names=books.show"));
    }

    private sealed class Member : IUrlRoutable
    {
        public object GetRouteKey(string? bindingField = null) => bindingField == "slug" ? "taylor" : "1";
    }
}
