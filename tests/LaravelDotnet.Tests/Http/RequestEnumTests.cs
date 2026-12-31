using System.Text;
using System.Text.Json.Serialization;
using LaravelDotnet.Http;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Http;

public class RequestEnumTests
{
    private enum Letter { [JsonStringEnumMemberName("A")] First, [JsonStringEnumMemberName("B")] Second }
    private enum Number { Minus = -1, Zero = 0, Plus = 1 }

    [Fact]
    public async Task RunsCallbackOnlyForMatchingEnumValues()
    {
        var request = new DefaultHttpContext().Request;
        request.QueryString = new("?status=A&invalid=invalid&empty=&zero=0");
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal(Letter.First, input.WhenEnum<Letter>("status", value => value));
        Assert.Equal("callback-First", input.WhenEnum<Letter>("status", value => $"callback-{value}"));
        Assert.Equal(Number.Zero, input.WhenEnum<Number>("zero", value => value));
        Assert.Same(input, input.WhenEnum<Letter>("status", _ => null));
        foreach (var key in new[] { "invalid", "empty", "missing" })
        {
            Assert.Same(input, input.WhenEnum<Letter>(key, _ => throw new InvalidOperationException()));
            Assert.Equal("default", input.WhenEnum<Letter>(key, _ => "wrong", () => "default"));
        }
        Assert.Throws<ArgumentException>(() => input.WhenEnum<Number>("status", _ => "wrong"));
    }

    [Fact]
    public async Task ReadsNamedAndIntegerEnumValues()
    {
        var request = new DefaultHttpContext().Request;
        request.ContentType = "application/json";
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes("""
            {"valid":"A","bad":"invalid","empty":"","minus":"-1","zero":"0","plus":1,"unknown":"-1024",
             "mixed":["A","invalid","B"],"numbers":["-1","0","1"]}
            """));
        var input = await request.ReadLaravelInputAsync();
        Assert.Equal(Letter.First, input.Enum<Letter>("valid", () => throw new InvalidOperationException()));
        Assert.Null(input.Enum<Letter>("bad"));
        Assert.Null(input.Enum<Letter>("empty"));
        Assert.Null(input.Enum<Letter>("missing"));
        Assert.Throws<ArgumentException>(() => input.Enum<Number>("valid"));
        Assert.Equal(Letter.Second, input.Enum<Letter>("bad", Letter.Second));
        Assert.Equal(Letter.Second, input.Enum<Letter>("missing", () => Letter.Second));
        Assert.Equal(Number.Minus, input.Enum<Number>("minus"));
        Assert.Equal(Number.Zero, input.Enum<Number>("zero"));
        Assert.Equal(Number.Plus, input.Enum<Number>("plus"));
        Assert.Null(input.Enum<Number>("unknown"));
        Assert.Equal(new Dictionary<string, Letter> { ["0"] = Letter.First, ["2"] = Letter.Second }, input.Enums<Letter>("mixed"));
        Assert.Equal(new[] { Number.Minus, Number.Zero, Number.Plus }, input.Enums<Number>("numbers").Values);
        Assert.Equal(Letter.First, input.Enums<Letter>("valid")["0"]);
        Assert.Empty(input.Enums<Letter>("missing"));
        Assert.Empty(input.Enums<Letter>("bad"));
        Assert.Empty(input.Enums<Letter>("empty"));
    }
}
