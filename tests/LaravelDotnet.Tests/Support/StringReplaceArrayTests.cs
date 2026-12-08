using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringReplaceArrayTests
{
    [Theory]
    [InlineData("?/?/?", "foo/bar/baz")]
    [InlineData("?/?/?/?", "foo/bar/baz/?")]
    [InlineData("?/?", "foo/bar")]
    public void SubstitutesInSequence(string input, string expected) =>
        Assert.Equal(expected, Str.ReplaceArray("?", new[] { "foo", "bar", "baz" }, input));

    [Fact]
    public void UsesValuesAndDoesNotRescanInsertedText()
    {
        Assert.Equal("?/?/?", Str.ReplaceArray("x", new[] { "foo", "bar", "baz" }, "?/?/?"));
        Assert.Equal("foo?/bar/baz", Str.ReplaceArray("?", new[] { "foo?", "bar", "baz" }, "?/?/?"));
        Assert.Equal("foo/bar", Str.ReplaceArray("?", new Dictionary<int, string> { [1] = "foo", [2] = "bar" }, "?/?"));
        Assert.Equal("foo/bar", Str.ReplaceArray("?", new Dictionary<string, string> { ["x"] = "foo", ["y"] = "bar" }, "?/?"));
        Assert.Equal("?/?/1", Str.ReplaceArray("?", new object?[] { new object(), null, true }, "?/?/?"));
    }
}
