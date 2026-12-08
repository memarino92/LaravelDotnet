using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringCharacterTests
{
    [Theory]
    [InlineData("foo bar baz", 11)]
    [InlineData("", 0)]
    [InlineData("A🚀e\u0301", 4)]
    public void CountsCodePoints(string value, int expected) => Assert.Equal(expected, Str.Length(value));

    [Theory]
    [InlineData("Привет, мир!", 1, "р")]
    [InlineData("「こんにちは世界」", 4, "ち")]
    [InlineData("Привет, world!", 8, "w")]
    [InlineData("「こんにちは世界」", -2, "界")]
    [InlineData("「こんにちは世界」", -200, null)]
    [InlineData("Привет, мир!", 100, null)]
    [InlineData("A🚀", -1, "🚀")]
    [InlineData("A🚀", 2, null)]
    [InlineData("", 0, null)]
    public void ReadsCodePointsFromEitherEnd(string value, int index, string? expected) =>
        Assert.Equal(expected, Str.CharAt(value, index));
}
