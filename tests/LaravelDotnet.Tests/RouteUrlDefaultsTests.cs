using LaravelDotnet.Routing;
using Xunit;

namespace LaravelDotnet.Tests;

public class RouteUrlDefaultsTests(NamedRouteApp app) : IClassFixture<NamedRouteApp>
{
    // RoutingUrlGeneratorTest::testUrlGenerationWithOptionalParameters
    [Fact]
    public void AllocatesPositionalArgumentsAroundDefaultedAndOptionalParameters()
    {
        var context = app.Context();
        context.SetRouteUrlDefaults(new { tenant = "defaultTenant", user = "defaultUser" });
        const string route = "tenant.post.user";
        Assert.Equal("/tenantPostUser/defaultTenant/post/defaultUser", context.RouteUrl(route, ["post"], false));
        Assert.Equal("/tenantPostUser/defaultTenant/post/user", context.RouteUrl(route, ["post", "user"], false));
        Assert.Equal("/tenantPostUser/defaultTenant/post/user/edit", context.RouteUrl(route, ["post", "user", "edit"], false));
        Assert.Equal("/tenantPostUser/tenant/post/user/edit", context.RouteUrl(route, ["tenant", "post", "user", "edit"], false));
        Assert.Equal("/tenantPostUser/defaultTenant/post/user/edit",
            context.RouteUrl(route, ["post", "edit"], false, named: new { user = "user" }));
    }

    // RoutingUrlGeneratorTest::testDefaultsCanBeCombinedWithExtraQueryParameters
    [Fact]
    public void UsesTheBindingFieldDefaultAndPreservesExtraQueryValues()
    {
        var context = app.Context();
        context.SetRouteUrlDefaults(new Dictionary<string, object?>
        {
            ["tenant"] = "defaultTenant",
            ["tenant:slug"] = "defaultTenantSlug",
        });
        Assert.Equal("/tenantSlugPost/defaultTenantSlug/post?extra=query",
            context.RouteUrl("tenant.slug.post", ["post"], false, named: new { extra = "query" }));
        Assert.Equal("/tenantSlugPost/slug/post?extra=query&preview",
            context.RouteUrl("tenant.slug.post", ["slug", "post", "preview"], false, named: new { extra = "query" }));
    }

    [Fact]
    public void MergesUpdatesWithinOneRequestAndUsesExplicitValuesFirst()
    {
        var context = app.Context();
        context.SetRouteUrlDefaults(new { post = "first", method = "edit" });
        context.SetRouteUrlDefaults(new { post = "second" });
        Assert.Equal("/post/second/edit", context.RouteUrl("post.method", absolute: false));
        Assert.Equal("/post/0/edit", context.RouteUrl("post.method", new { post = 0 }, false));
        Assert.Equal("/", context.RouteUrl("home", absolute: false));
        Assert.Throws<InvalidOperationException>(() => app.Context().RouteUrl("post.method"));
    }
}
