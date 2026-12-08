using LaravelDotnet.Http;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Http;

public class RequestHeaderTests
{
    [Fact]
    public void ReadsHeadersAndUserAgent()
    {
        var request = new DefaultHttpContext().Request;
        request.Headers["Do-This"] = new[] { "foo", "bar" };
        request.Headers.UserAgent = "Laravel";
        Assert.Equal("foo", request.Header("do-this"));
        Assert.Equal("foo", request.Header("DO_THIS"));
        Assert.Equal("default", request.Header("do-that", "default"));
        Assert.True(request.HasHeader("Do-This"));
        Assert.False(request.HasHeader("do-that"));
        Assert.Equal(new[] { "foo", "bar" }, request.Header()["do-this"]);
        Assert.Equal("Laravel", request.UserAgent());
    }

    [Fact]
    public void ReadsCookieValuesAndDefaults()
    {
        var request = new DefaultHttpContext().Request;
        request.Headers.Cookie = "name=Taylor; foo=bar";
        Assert.Equal(new Dictionary<string, string> { ["name"] = "Taylor", ["foo"] = "bar" }, request.Cookie());
        Assert.Equal("Taylor", request.Cookie("name"));
        Assert.Equal("Taylor", request.Cookie("name", "Amir"));
        Assert.Equal("Bob", request.Cookie("unknown", "Bob"));
        Assert.True(request.HasCookie("foo"));
        Assert.False(request.HasCookie("qu"));
        Assert.Null(request.Cookie("Name"));
    }

    [Theory]
    [InlineData("Bearer fooBearerbar", "fooBearerbar")]
    [InlineData("bearer fooBearerbar", "fooBearerbar")]
    [InlineData("Basic foo, Bearer bar", "bar")]
    [InlineData("Bearer foo,bar", "foo")]
    [InlineData("bearer foo,bar", "foo")]
    [InlineData("foo,bar", null)]
    [InlineData("Bearer first, Bearer second", "second")]
    [InlineData("Bearer ", "")]
    [InlineData(null, null)]
    public void ExtractsBearerToken(string? header, string? expected)
    {
        var request = new DefaultHttpContext().Request;
        if (header is not null) request.Headers.Authorization = header;
        Assert.Equal(expected, request.BearerToken());
    }

    [Theory]
    [InlineData("X-Moz", "", false)]
    [InlineData("X-Moz", "prefetch", true)]
    [InlineData("X-Moz", "Prefetch", true)]
    [InlineData("Purpose", "", false)]
    [InlineData("Purpose", "prefetch", true)]
    [InlineData("Purpose", "Prefetch", true)]
    [InlineData("Purpose", "prefetch;prerender", false)]
    [InlineData("Sec-Purpose", "", false)]
    [InlineData("Sec-Purpose", "prefetch", true)]
    [InlineData("Sec-Purpose", "Prefetch", true)]
    [InlineData("Sec-Purpose", "prefetch;prerender", true)]
    [InlineData("Sec-Purpose", "prefetch;anonymous-client-ip", true)]
    [InlineData("Sec-Purpose", "Prefetch ;prerender", true)]
    [InlineData("Sec-Purpose", "prefetchfoo", false)]
    [InlineData("Sec-Purpose", "foo;prefetch", false)]
    public void RecognizesPrefetchHeaders(string header, string value, bool expected)
    {
        var request = new DefaultHttpContext().Request;
        Assert.False(request.IsPrefetch());
        request.Headers[header] = value;
        Assert.Equal(expected, request.IsPrefetch());
    }

    [Fact]
    public void RecognizesAjaxAndPjaxHeaders()
    {
        var request = new DefaultHttpContext().Request;
        Assert.False(request.IsAjax());
        Assert.False(request.IsPjax());
        request.Headers["X-Requested-With"] = "XMLHttpRequest";
        Assert.True(request.IsAjax());
        request.Headers["X-Requested-With"] = "";
        Assert.False(request.IsAjax());
        request.Headers["X-PJAX"] = "true";
        Assert.True(request.IsPjax());
        request.Headers["X-PJAX"] = "false";
        Assert.True(request.IsPjax());
        request.Headers["X-PJAX"] = "0";
        Assert.False(request.IsPjax());
        request.Headers["X-PJAX"] = "";
        Assert.False(request.IsPjax());
    }
}
