using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringBetweenTests
{
    [Theory]
    [InlineData("abc", "", "c", "abc")]
    [InlineData("abc", "a", "", "abc")]
    [InlineData("abc", "", "", "abc")]
    [InlineData("abc", "a", "c", "b")]
    [InlineData("dddabc", "a", "c", "b")]
    [InlineData("abcddd", "a", "c", "b")]
    [InlineData("dddabcddd", "a", "c", "b")]
    [InlineData("hannah", "ha", "ah", "nn")]
    [InlineData("[a]ab[b]", "[", "]", "a]ab[b")]
    [InlineData("foofoobar", "foo", "bar", "foo")]
    [InlineData("foobarbar", "foo", "bar", "bar")]
    [InlineData("12345", 1, 5, "234")]
    [InlineData("123456789", "123", "6789", "45")]
    [InlineData("nothing", "foo", "bar", "nothing")]
    public void Between(string input, object from, object to, string expected) =>
        Assert.Equal(expected, Str.Between(input, from, to));

    [Theory]
    [InlineData("abc", "", "c", "abc")]
    [InlineData("abc", "a", "", "abc")]
    [InlineData("abc", "", "", "abc")]
    [InlineData("abc", "a", "c", "b")]
    [InlineData("dddabc", "a", "c", "b")]
    [InlineData("abcddd", "a", "c", "b")]
    [InlineData("dddabcddd", "a", "c", "b")]
    [InlineData("hannah", "ha", "ah", "nn")]
    [InlineData("[a]ab[b]", "[", "]", "a")]
    [InlineData("foofoobar", "foo", "bar", "foo")]
    [InlineData("foobarbar", "foo", "bar", "")]
    public void BetweenFirst(string input, object from, object to, string expected) =>
        Assert.Equal(expected, Str.BetweenFirst(input, from, to));
}
