using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringPositionTests
{
    [Theory]
    [InlineData("Hello, World!", "W", 0, 7)]
    [InlineData("This is a test string.", "test", 0, 10)]
    [InlineData("This is a test string, test again.", "test", 15, 23)]
    [InlineData("Hello, World!", "Hello", 0, 0)]
    [InlineData("Hello, World!", "World!", 0, 7)]
    [InlineData("This is a tEsT string.", "tEsT", 0, 10)]
    [InlineData("Hello, World!", "W", -6, 7)]
    [InlineData("Äpfel, Birnen und Kirschen", "Kirschen", -10, 18)]
    [InlineData("@%€/=!\"][$", "$", 0, 9)]
    [InlineData("Hello, World!", "w", 0, null)]
    [InlineData("Hello, World!", "X", 0, null)]
    [InlineData("", "test", 0, null)]
    [InlineData("🚀a🚀b", "🚀", 1, 2)]
    [InlineData("🚀a🚀b", "b", -1, 3)]
    [InlineData("🚀a", "", 2, 2)]
    public void ReturnsCodePointPosition(string value, string needle, int offset, int? expected) =>
        Assert.Equal(expected, Str.Position(value, needle, offset));

    [Theory]
    [InlineData(-3)]
    [InlineData(3)]
    public void RejectsInvalidStartingOffset(int offset) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Str.Position("🚀a", "", offset));
}
