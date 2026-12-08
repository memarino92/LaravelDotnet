using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringRepeatReverseTests
{
    [Theory]
    [InlineData("Hello", 0, "")]
    [InlineData("Hello", 1, "Hello")]
    [InlineData("a", 5, "aaaaa")]
    [InlineData("", 5, "")]
    [InlineData("ab", 3, "ababab")]
    public void RepeatsEntireString(string value, int times, string expected) =>
        Assert.Equal(expected, Str.Repeat(value, times));

    [Fact]
    public void RejectsNegativeTimes() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Str.Repeat("Hello", -2));

    [Theory]
    [InlineData("raBooF", "FooBar")]
    [InlineData("őtüzsineT", "Teniszütő")]
    [InlineData("☆etyBitluM❤", "❤MultiByte☆")]
    [InlineData("A🚀B", "B🚀A")]
    [InlineData("e\u0301", "\u0301e")]
    public void ReversesUnicodeCodePoints(string value, string expected) =>
        Assert.Equal(expected, Str.Reverse(value));
}
