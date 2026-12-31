using System.Text;
using System.Text.Json;
using LaravelDotnet.Http;
using LaravelDotnet.Tests.Support;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Http;

public sealed class RequestUriTests
{
    public static IEnumerable<object[]> Cases()
    {
        var index = 0;
        foreach (var name in new[] { "request-uri", "request-query-mutations" })
        {
            using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name + ".json")));
            foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [index++, row.GetRawText()];
        }
    }
    [Theory, MemberData(nameof(Cases))]
    public void RequestUrlsMatchPinnedLaravel(int index, string json)
    {
        using var row = JsonDocument.Parse(json);
        foreach (var step in row.RootElement.GetProperty("events").EnumerateArray())
        {
            var request = new DefaultHttpContext().Request;
            request.Scheme = step.GetProperty("scheme").GetString()!;
            request.Host = new HostString(step.GetProperty("host").GetString()!);
            request.PathBase = PathString.FromUriComponent(step.GetProperty("base").GetString()!);
            request.Path = PathString.FromUriComponent(step.GetProperty("path").GetString()!);
            var query = Encoding.UTF8.GetString(Convert.FromBase64String(step.GetProperty("query").GetString()!));
            request.QueryString = new QueryString(query.Length == 0 ? "" : "?" + query);
            var args = step.GetProperty("arguments").EnumerateArray().Select(UriValueTests.Decode).ToArray();
            var method = step.GetProperty("method").GetString();
            object? result = method switch
            {
                "fullUrl" => request.FullUrl(),
                "uri" => request.Uri().Value(),
                "fullUrlWithQuery" => request.FullUrlWithQuery((Dictionary<string, object?>)args[0]!),
                "fullUrlWithoutQuery" => request.FullUrlWithoutQuery(args[0] is string key ? [key] : ((Dictionary<string, object?>)args[0]!).Values.Cast<string>().ToArray()),
                "fullUrlIs" => request.FullUrlIs(args.Cast<string>().ToArray()),
                _ => throw new InvalidOperationException(method)
            };
            UriValueTests.Compare(step.GetProperty("result"), result, "request URI " + index + " " + method);
        }
    }
    [Fact]
    public void UriValuesPreserveMountPathsAndRemainIndependentOfRequestChanges()
    {
        var request = new DefaultHttpContext().Request;
        request.Scheme = "https"; request.Host = new HostString("example.com");
        request.PathBase = "/shop"; request.Path = "/products/";
        request.QueryString = new QueryString("?a_b=one&a.b=two&raw=%FF");
        var uri = request.Uri();
        Assert.Equal("https://example.com/shop/products?a_b=one&a.b=two&raw=%FF", uri.Value());
        Assert.Equal(new byte[] { 0xff }, uri.Query().GetUtf8("raw"));
        var changed = uri.WithQuery(new Dictionary<string, object?> { ["page"] = 2 });
        Assert.Equal(2, changed.Query().Integer("page"));
        Assert.Null(uri.Query().Get("page"));
        request.QueryString = new QueryString("?page=3");
        Assert.Equal(3, request.Uri().Query().Integer("page"));
        Assert.Equal("https://example.com/shop/products?a_b=one&a.b=two&raw=%FF", uri.Value());
    }

    [Fact]
    public void QueryMutationsPreserveBinaryValuesAndLeaveTheRequestUnchanged()
    {
        var request = new DefaultHttpContext().Request;
        request.Scheme = "https"; request.Host = new HostString("example.com"); request.Path = "/";
        request.PathBase = "/shop"; request.QueryString = new QueryString("?a=%FF&nested[one]=first&nested[two]=second");
        Assert.Equal("https://example.com/shop?a=%FF&nested%5Bone%5D=first&nested%5Btwo%5D=second&page=2", request.FullUrlWithQuery(new Dictionary<string, object?> { ["page"] = 2 }));
        Assert.Equal("https://example.com/shop?a=%FF&nested%5Btwo%5D=second", request.FullUrlWithoutQuery("nested.one"));
        Assert.Equal("?a=%FF&nested[one]=first&nested[two]=second", request.QueryString.Value);
    }

}
