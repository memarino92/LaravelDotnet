using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringSubstringCountTests
{
    [Theory]
    [InlineData("laravelPHPFramework", "a", 0, null, 3)]
    [InlineData("laravelPHPFramework", "z", 0, null, 0)]
    [InlineData("laravelPHPFramework", "l", 2, null, 1)]
    [InlineData("laravelPHPFramework", "z", 2, null, 0)]
    [InlineData("laravelPHPFramework", "k", -1, null, 1)]
    [InlineData("laravelPHPFramework", "a", 1, 2, 1)]
    [InlineData("laravelPHPFramework", "a", 1, -2, 3)]
    [InlineData("laravelPHPFramework", "a", -10, -3, 1)]
    [InlineData("سلام سلام سلام", "سلام", 0, null, 3)]
    [InlineData("سلام سلام سلام", "سلام", 5, null, 2)]
    [InlineData("سلام سلام سلام", "سلام", 0, 14, 3)]
    [InlineData("سلام سلام سلام", "سلام", 5, 4, 1)]
    [InlineData("سلام سلام سلام", "سلام", -4, null, 1)]
    [InlineData("ab🙂cd🙂ef", "🙂", 0, 6, 2)]
    [InlineData("ab🙂cd🙂ef", "🙂", 3, null, 1)]
    [InlineData("ab🙂cd🙂ef", "🙂", 1, -1, 2)]
    [InlineData("aaa", "aa", 0, null, 1)]
    public void CountsNonOverlappingMatches(string value, string needle, int offset, int? length, int expected)
    {
        Assert.Equal(expected, Str.SubstrCount(value, needle, offset, length));
    }

    [Fact]
    public void RejectsEmptyNeedle()
    {
        Assert.Throws<ArgumentException>(() => Str.SubstrCount("abc", ""));
    }
}
