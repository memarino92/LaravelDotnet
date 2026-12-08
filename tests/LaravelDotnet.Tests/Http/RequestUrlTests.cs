using LaravelDotnet.Http;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Http;

// HttpRequestTest::testUrlMethod, testFullUrlMethod, testFullUrlWithoutQueryMethod and testFullUrlIsMethod.
public class RequestUrlTests
{
    [Theory]
    [InlineData("", "http://example.com")]
    [InlineData("/", "http://example.com")]
    [InlineData("/shop/", "http://example.com/shop")]
    [InlineData("/my store", "http://example.com/my%20store")]
    public void RootIncludesOnlyTheOriginAndApplicationBase(string pathBase, string expected)
    {
        var request = new DefaultHttpContext().Request;
        request.Scheme = "http";
        request.Host = new HostString("example.com");
        request.PathBase = pathBase;
        request.Path = "/foo/bar/script.php";
        request.QueryString = new("?test");
        Assert.Equal(expected, request.Root());
    }

    [Theory]
    [InlineData("http", "example.com", "example.com", "example.com")]
    [InlineData("https", "example.com", "example.com", "example.com")]
    [InlineData("http", "example.com:8080", "example.com", "example.com:8080")]
    [InlineData("https", "example.com:8080", "example.com", "example.com:8080")]
    [InlineData("http", "EXAMPLE.COM:80", "example.com", "example.com")]
    [InlineData("https", "example.com:443", "example.com", "example.com")]
    [InlineData("https", "[::1]:8080", "[::1]", "[::1]:8080")]
    public void ReadsHostAndScheme(string scheme, string authority, string host, string httpHost)
    {
        var request = new DefaultHttpContext().Request;
        request.Scheme = scheme;
        request.Host = new HostString(authority);
        Assert.Equal(host, request.LaravelHost());
        Assert.Equal(httpHost, request.HttpHost());
        Assert.Equal(scheme + "://" + httpHost, request.SchemeAndHttpHost());
    }

    [Theory]
    [InlineData("/foo/bar/", "?name=taylor", "https://foo.com/foo/bar?name=taylor")]
    [InlineData("/", "", "https://foo.com")]
    [InlineData("/", "?a=b", "https://foo.com/?a=b")]
    [InlineData("/foo", "?z=last&a.b=with+spaces&a.b=new+value", "https://foo.com/foo?a.b=new%20value&z=last")]
    [InlineData("/foo", "?tags[]=a&tags[]=b", "https://foo.com/foo?tags%5B0%5D=a&tags%5B1%5D=b")]
    [InlineData("/foo", "?10=ten&2=two", "https://foo.com/foo?2=two&10=ten")]
    public void FullUrlNormalizesPathsAndQueryStrings(string path, string query, string expected)
    {
        var request = Request(path, query);
        Assert.Equal(expected, request.FullUrl());
        Assert.Equal(expected.Split('?')[0].TrimEnd('/'), request.LaravelUrl());
        Assert.True(request.FullUrlIs("https://foo.com*"));
        Assert.False(request.FullUrlIs("foo.com*"));
    }

    [Fact]
    public void AddingAndRemovingKeysPreservesRequestQueryAndMountPath()
    {
        var request = Request("/", "?a=b&c=d");
        Assert.Equal("https://foo.com/?a=c&c=d&coupon=two%20words",
            request.FullUrlWithQuery(new Dictionary<string, object?> { ["a"] = "c", ["coupon"] = "two words" }));
        Assert.Equal("https://foo.com/?c=d", request.FullUrlWithoutQuery("a"));
        Assert.Equal("https://foo.com", request.FullUrlWithoutQuery("a", "c"));
        request.PathBase = "/shop";
        Assert.Equal("https://foo.com/shop?a=b&c=d", request.FullUrl());
        Assert.Equal("?a=b&c=d", request.QueryString.Value);
    }

    [Fact]
    public void NestedQueryOmitsNullAndEncodesBooleansAndBracketKeys()
    {
        var query = Arr.Query(new Dictionary<string, object?> { ["filters"] = new object?[] { true, null, false }, ["q"] = "a+b" });
        Assert.Equal("filters%5B0%5D=1&filters%5B2%5D=0&q=a%2Bb", query);
    }

    private static HttpRequest Request(string path, string query)
    {
        var request = new DefaultHttpContext().Request;
        request.Scheme = "https";
        request.Host = new HostString("foo.com", 443);
        request.Path = path;
        request.QueryString = new QueryString(query);
        return request;
    }
}
