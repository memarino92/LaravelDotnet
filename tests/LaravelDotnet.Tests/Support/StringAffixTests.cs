using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringAffixTests
{
    // SupportStrTest::testStrStart and testFinish.
    [Theory]
    [InlineData("test/string", "/", "/test/string")]
    [InlineData("/test/string", "/", "/test/string")]
    [InlineData("//test/string", "/", "/test/string")]
    [InlineData("test/string", "", "test/string")]
    [InlineData("", "", "")]
    public void Start(string value, string prefix, string expected) =>
        Assert.Equal(expected, Str.Start(value, prefix));

    [Theory]
    [InlineData("ab", "bc", "abbc")]
    [InlineData("abbcbc", "bc", "abbc")]
    [InlineData("abcbbcbc", "bc", "abcbbc")]
    [InlineData("test/string", "/", "test/string/")]
    [InlineData("test/string/", "/", "test/string/")]
    [InlineData("test/string//", "/", "test/string/")]
    [InlineData("test/string", "", "test/string")]
    [InlineData("", "", "")]
    public void Finish(string value, string suffix, string expected) =>
        Assert.Equal(expected, Str.Finish(value, suffix));
}
