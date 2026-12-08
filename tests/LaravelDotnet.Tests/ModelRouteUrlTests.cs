using LaravelDotnet.Routing;
using Xunit;

namespace LaravelDotnet.Tests;

// RoutingUrlGeneratorTest::testRoutableInterfaceRouting and its four variants in the pinned Laravel suite.
public class ModelRouteUrlTests(NamedRouteApp app) : IClassFixture<NamedRouteApp>
{
    private sealed record Model(int Key, string Slug) : IUrlRoutable
    {
        public object GetRouteKey(string? bindingField = null) => bindingField switch
        {
            null => Key,
            "slug" => Slug,
            _ => throw new ArgumentOutOfRangeException(nameof(bindingField))
        };
    }

    [Fact]
    public void AcceptsModelsDirectlyByNameAndByPosition()
    {
        var context = app.Context();
        var model = new Model(27, "latest post");
        Assert.Equal("/post/27", context.RouteUrl("post.method", model, false));
        Assert.Equal("/post/27", context.RouteUrl("post.method", [model], false));
        Assert.Equal("/posts/latest%20post", context.RouteUrl("posts.show", new { post = model }, false));
        Assert.Equal("/posts/latest%20post", context.RouteUrl("posts.show", [model], false));
        Assert.Equal("/posts/latest%20post", context.RouteUrl("posts.show", new { Post = model }, false));
    }

    [Fact]
    public void SelectsEachBindingFieldAfterMatchingTheArgumentToItsSlot()
    {
        var context = app.Context();
        var first = new Model(1, "first");
        var second = new Model(2, "second");
        Assert.Equal("/foo/1/second", context.RouteUrl("model.pair", new { baz = second, bar = first }, false));
        Assert.Equal("/foo/1/second", context.RouteUrl("model.pair", [first, second], false));
        Assert.Equal("/foo/1/second", context.RouteUrl("model.pair", [second], false, named: new { bar = first }));
    }

    [Fact]
    public void UsesDefaultKeysInBareAndNamedQueryEntries()
    {
        var context = app.Context();
        var model = new Model(0, "custom");
        Assert.Equal("/?0", context.RouteUrl("home", model, false));
        Assert.Equal("/?0", context.RouteUrl("home", [model], false));
        Assert.Equal("/?foo=0", context.RouteUrl("home", new { foo = model }, false));
    }
}
