using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringWrapTests
{
    // SupportStrTest::testWrap and testUnwrap.
    [Theory]
    [InlineData("value", "\"", null, "\"value\"")]
    [InlineData("-bar-", "foo", "baz", "foo-bar-baz")]
    [InlineData("value", "[", "", "[value")]
    public void Wrap(string value, string before, string? after, string expected) =>
        Assert.Equal(expected, Str.Wrap(value, before, after));

    [Theory]
    [InlineData("\"value\"", "\"", null, "value")]
    [InlineData("\"value", "\"", null, "value")]
    [InlineData("value\"", "\"", null, "value")]
    [InlineData("foo-bar-baz", "foo-", "-baz", "bar")]
    [InlineData("{some: \"json\"}", "{", "}", "some: \"json\"")]
    [InlineData("[[value]]", "[", "]", "[value]")]
    [InlineData("🌊value🌊", "🌊", null, "value")]
    public void Unwrap(string value, string before, string? after, string expected) =>
        Assert.Equal(expected, Str.Unwrap(value, before, after));
}
