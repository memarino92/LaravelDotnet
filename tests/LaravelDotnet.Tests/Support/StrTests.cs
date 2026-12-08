using LaravelDotnet.Routing;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StrTests
{
    // SupportStrTest::testIs
    [Theory]
    [InlineData("/", "/", true)]
    [InlineData("/", " /", false)]
    [InlineData("/", "/a", false)]
    [InlineData("foo/*", "foo/bar/baz", true)]
    [InlineData("*@*", @"App\Class@method", true)]
    [InlineData("*@*", "@method", true)]
    [InlineData("*@*", @"app\Class@", true)]
    [InlineData("*BAZ*", "foo/bar/baz", false)]
    [InlineData("*/foo", "blah/baz/foo", true)]
    [InlineData("ab*bc", "abc", false)]
    [InlineData("a**b*c", "a\nb\nc", true)]
    [InlineData(".*", "abc", false)]
    public void IsMatchesWholeValues(string pattern, string value, bool expected) =>
        Assert.Equal(expected, Str.Is(pattern, value));

    [Fact]
    public void SupportsMultiplePatternsOptionalCaseFoldingAndScalarValues()
    {
        Assert.True(Str.IsAny(["A*", "B*"], "a/", ignoreCase: true));
        Assert.False(Str.IsAny(["A*", "B*"], "f/", ignoreCase: true));
        Assert.True(Str.Is("*BAZ*", "foo/bar/baz", ignoreCase: true));
        Assert.True(Str.IsAny(["*2*", "b*"], 11211));
        Assert.False(Str.IsAny([], "test"));
        Assert.False(Str.Is(null, 0));
        Assert.True(Str.IsAny([null], null));
    }

    // HttpRequestTest::testRouteIsMethod
    [Fact]
    public void RouteIsReadsTheCurrentEndpointAndMatchesAnySuppliedPattern()
    {
        var context = new DefaultHttpContext();
        Assert.False(context.RouteIs("*"));
        context.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new EndpointNameMetadata("foo.bar")), "foo"));
        Assert.True(context.RouteIs("foo.bar"));
        Assert.True(context.RouteIs("other", "*bar"));
        Assert.False(context.RouteIs("FOO*", "foo.foo"));
        Assert.False(context.RouteIs());
    }
}
