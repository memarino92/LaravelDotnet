using System.Text;
using LaravelDotnet.Http;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Http;

// HttpRequestTest::testInputMethod, testQueryMethod, testPostMethod, testJSONMethod and testJSONMethodDecodesTopLevelZero.
public class RequestInputTests
{
    [Fact]
    public async Task JsonTakesPrecedenceAtTheRootAndLeavesTheBodyReadable()
    {
        const string json = """{"user":{"name":"Taylor"},"n":null,"users":[{"id":1},{"id":2}]}""";
        var request = Make("GET", "application/vnd.example+json", json, "?user[missing]=query&n=present&page=2");
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal("Taylor", input.Input("user.name"));
        Assert.Equal("fallback", input.Input("user.missing", "fallback"));
        Assert.Equal("2", input.Input("page"));
        Assert.Null(input.Input("n", "fallback"));
        Assert.Equal("present", input.Query("n"));
        Assert.Equal(new object?[] { 1L, 2L }, Assert.IsType<object?[]>(input.Input("users.*.id")));
        Assert.Equal(2L, input.Input("users.{last}.id"));
        Assert.Equal(0, request.Body.Position);
        using var reader = new StreamReader(request.Body);
        Assert.Equal(json, await reader.ReadToEndAsync());
    }

    [Theory]
    [InlineData("0", true)]
    [InlineData("null", false)]
    [InlineData("invalid", false)]
    [InlineData("", false)]
    public async Task TopLevelZeroAndInvalidJsonFollowThePhpInputBag(string json, bool hasZero)
    {
        var input = await Make("POST", "application/json", json, "").ReadLaravelInputAsync();
        Assert.Equal(hasZero, input.AllInput().ContainsKey("0"));
        if (hasZero) Assert.Equal(0L, input.Input("0"));
    }

    [Fact]
    public async Task FormFieldsAndQueryFieldsRemainSeparatelyAccessible()
    {
        var request = Make("POST", "application/x-www-form-urlencoded", "name=body&users[]=Taylor&users[]=Mohamed+Said",
            "?name=query&items[]=a&items[]=b");
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal("body", input.Body("name"));
        Assert.Equal("body", input.Input("name"));
        Assert.Equal("query", input.Query("name"));
        Assert.Equal(new object?[] { "a", "b" }, Assert.IsType<object?[]>(input.Query("items")));
        Assert.Equal("Mohamed Said", input.Input("users.1"));
        Assert.Equal("default", input.Input("missing", "default"));
        var copy = input.AllInput();
        Assert.IsType<object?[]>(copy["users"])[0] = "changed";
        Assert.Equal("Taylor", input.Input("users.0"));
    }

    private static HttpRequest Make(string method, string contentType, string body, string query)
    {
        var request = new DefaultHttpContext().Request;
        request.Method = method;
        request.ContentType = contentType;
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        request.ContentLength = request.Body.Length;
        request.QueryString = new QueryString(query);
        return request;
    }
}
