using System.Net;
using LaravelDotnet.Routing;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaravelDotnet.Tests;

public class ResourceVerbTests
{
    // RoutingRouteTest::testResourceRouting uses ajouter and modifier as the resource verbs.
    [Theory]
    [InlineData(false, "create", "edit")]
    [InlineData(true, "ajouter", "modifier")]
    public async Task FormPagePathsUseTheApplicationsConfiguredVerbs(bool localized, string create, string edit)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        if (localized) builder.Services.Configure<ResourceVerbs>(verbs =>
        {
            verbs.Create = "ajouter";
            verbs.Edit = "modifier";
        });
        await using var app = builder.Build();
        app.MapLaravelResource("foo", "foo", new(Create: () => "create", Edit: (string foo) => "edit " + foo));
        app.MapLaravelSingleton("avatar", new(Create: () => "create", Edit: () => "edit"), SingletonMode.Creatable);
        app.MapLaravelGet("/link", (HttpContext ctx, string name) =>
            ctx.RouteUrl(name, name == "foo.edit" ? new { foo = 42 } : null, absolute: false));
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        foreach (var (route, url, body) in new[]
        {
            ("foo.create", "/foo/" + create, "create"), ("foo.edit", "/foo/42/" + edit, "edit 42"),
            ("avatar.create", "/avatar/" + create, "create"), ("avatar.edit", "/avatar/" + edit, "edit")
        })
        {
            Assert.Equal(url, await client.GetStringAsync("/link?name=" + route));
            Assert.Equal(body, await client.GetStringAsync(url));
        }
        if (localized)
        {
            using var oldUrl = await client.GetAsync("/avatar/edit");
            Assert.Equal(HttpStatusCode.NotFound, oldUrl.StatusCode);
        }
    }
}
