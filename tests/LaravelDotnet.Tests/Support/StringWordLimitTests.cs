using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringWordLimitTests
{
    [Theory]
    [InlineData("Taylor Otwell", 1, "...", "Taylor...")]
    [InlineData("Taylor Otwell", 1, "___", "Taylor___")]
    [InlineData("Taylor Otwell", 3, "...", "Taylor Otwell")]
    [InlineData("Taylor Otwell", -1, "...", "Taylor Otwell")]
    [InlineData("", 3, "...", "")]
    [InlineData("这是 段中文", 1, "...", "这是...")]
    [InlineData("这是 段中文", 1, "___", "这是___")]
    [InlineData("这是-段中文", 3, "___", "这是-段中文")]
    [InlineData("这是     段中文", 1, "___", "这是___")]
    [InlineData(" Taylor Otwell ", 3, "...", " Taylor Otwell ")]
    [InlineData(" Taylor Otwell ", 1, "...", " Taylor...")]
    [InlineData("one\u00a0two", 1, "...", "one\u00a0...")]
    public void LimitsWholeWords(string input, int words, string end, string expected)
    {
        Assert.Equal(expected, Str.Words(input, words, end));
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("\u00a0")]
    [InlineData("   ")]
    [InlineData("\t\t\t")]
    public void PreservesWhitespaceOnlyInput(string input)
    {
        Assert.Equal(input, Str.Words(input));
    }
}
