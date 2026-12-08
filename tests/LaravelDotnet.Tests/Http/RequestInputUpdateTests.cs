using System.Text;
using LaravelDotnet.Http;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Http;

public class RequestInputUpdateTests
{
    [Fact]
    public async Task ReadsInputBeforeRouteParametersIncludingExplicitNull()
    {
        var request = new DefaultHttpContext().Request;
        request.ContentType = "application/json";
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes("""{"name":null,"foo":{"bar":null,"baz":""}}"""));
        request.RouteValues["name"] = "Taylor";
        request.RouteValues["id"] = "foo";
        var input = await request.ReadLaravelInputAsync();
        Assert.True(input.ContainsKey("name"));
        Assert.Null(input["name"]);
        Assert.True(input.ContainsKey("foo.bar"));
        Assert.Null(input["foo.bar"]);
        Assert.True(input.ContainsKey("foo.baz"));
        Assert.Equal("", input["foo.baz"]);
        Assert.True(input.ContainsKey("id"));
        Assert.Equal("foo", input["id"]);
        Assert.False(input.ContainsKey("absent"));
        Assert.Null(input["absent"]);
    }

    [Fact]
    public async Task SetsAndRemovesLiteralKeysOnTheActiveSource()
    {
        var request = new DefaultHttpContext().Request;
        request.Method = "HEAD";
        request.QueryString = new("?name=Taylor");
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal("Taylor", input["name"]);
        input["name.first"] = "literal";
        Assert.Equal("literal", input.Query("name.first"));
        input.Remove("name");
        Assert.Null(input.Input("name"));
        Assert.Equal("literal", input["name.first"]);
        input.Remove("name.first");
        Assert.False(input.ContainsKey("name.first"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MergesDottedKeysAndLiteralAsterisks(bool json)
    {
        var request = new DefaultHttpContext().Request;
        request.Method = json ? "POST" : "GET";
        request.QueryString = new("?name=Taylor&fallback=query");
        if (json)
        {
            request.ContentType = "application/json";
            request.Body = new MemoryStream(Encoding.UTF8.GetBytes("""{"name":"Taylor"}"""));
        }
        var input = await request.ReadLaravelInputAsync();
        Assert.Same(input, input.Merge(new Dictionary<string, object?>
            { ["buddy"] = "Dayle", ["profile.name"] = "Taylor", ["profile.email"] = "taylor@example.org", ["*"] = 226 }));
        Assert.Equal("Taylor", input.Input("name"));
        Assert.Equal("Dayle", input.Input("buddy"));
        Assert.Equal(226, input.AllInput()["*"]);
        input.Merge(new Dictionary<string, object?> { ["profile.name"] = "Otwell", ["profile.*"] = "masked" });
        Assert.Equal("Otwell", input.Input("profile.name"));
        Assert.Equal("taylor@example.org", input.Input("profile.email"));
        Assert.Equal("masked", Assert.IsType<Dictionary<string, object?>>(input.Input("profile"))["*"]);
        Assert.Equal("Dayle", json ? input.Body("buddy") : input.Query("buddy"));
        Assert.Same(input, input.Replace(new Dictionary<string, object?> { ["buddy"] = "Bob" }));
        Assert.Null(input.Input("profile"));
        Assert.Equal("Bob", input.Input("buddy"));
        Assert.Equal(json ? "Taylor" : null, input.Input("name"));
        Assert.Equal(json ? "query" : null, input.Input("fallback"));
    }

    [Fact]
    public async Task MergesOnlyInitiallyMissingKeys()
    {
        var request = new DefaultHttpContext().Request;
        request.Method = "GET";
        request.QueryString = new("?user[first_name]=Taylor&boolean_setting=1");
        var input = await request.ReadLaravelInputAsync();
        var updates = new Dictionary<string, object?>
            { ["user.first_name"] = "John", ["user.last_name"] = "Otwell", ["boolean_setting"] = 0, ["*"] = 226 };
        Assert.Same(input, input.MergeIfMissing(updates));
        Assert.Equal("Taylor", input.Input("user.first_name"));
        Assert.Equal("Otwell", input.Input("user.last_name"));
        Assert.Equal("1", input.Input("boolean_setting"));
        Assert.Equal(226, input.AllInput()["*"]);
    }
}
