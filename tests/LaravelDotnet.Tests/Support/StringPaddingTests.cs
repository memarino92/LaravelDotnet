using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringPaddingTests
{
    [Theory]
    [InlineData("Alien", 10, "-=", "-=-=-Alien", "Alien-=-=-", "-=Alien-=-")]
    [InlineData("Alien", 10, "_", "_____Alien", "Alien_____", "__Alien___")]
    [InlineData("❤MultiByte☆", 16, "❤☆", "❤☆❤☆❤❤MultiByte☆", "❤MultiByte☆❤☆❤☆❤", "❤☆❤MultiByte☆❤☆❤")]
    [InlineData("🦊", 4, "🌙⭐", "🌙⭐🌙🦊", "🦊🌙⭐🌙", "🌙🦊🌙⭐")]
    [InlineData("Alien", -1, "_", "Alien", "Alien", "Alien")]
    public void PadsByUnicodeCodePoint(string value, int length, string pad, string left, string right, string both)
    {
        Assert.Equal(left, Str.PadLeft(value, length, pad));
        Assert.Equal(right, Str.PadRight(value, length, pad));
        Assert.Equal(both, Str.PadBoth(value, length, pad));
    }

    [Theory]
    [InlineData("Alien", 10)]
    [InlineData("❤MultiByte☆", 16)]
    public void DefaultsToSpaces(string value, int length)
    {
        Assert.Equal("     " + value, Str.PadLeft(value, length));
        Assert.Equal(value + "     ", Str.PadRight(value, length));
        Assert.Equal("  " + value + "   ", Str.PadBoth(value, length));
    }
}
