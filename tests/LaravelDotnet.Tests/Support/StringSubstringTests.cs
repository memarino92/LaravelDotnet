using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class StringSubstringTests
{
    [Theory]
    [InlineData("abcdef", 2, "ab")]
    [InlineData("abcdef", -2, "ef")]
    [InlineData("abcdef", 0, "")]
    [InlineData("", 2, "")]
    [InlineData("abcdef", 10, "abcdef")]
    [InlineData("abcdef", 6, "abcdef")]
    [InlineData("üöä", 1, "ü")]
    [InlineData("A🚀", -1, "🚀")]
    [InlineData("abc", int.MinValue, "abc")]
    public void TakesCodePointsFromEitherEnd(string text, int limit, string expected) =>
        Assert.Equal(expected, Str.Take(text, limit));

    [Theory]
    [InlineData("БГДЖИЛЁ", -1, null, "Ё")]
    [InlineData("БГДЖИЛЁ", -2, null, "ЛЁ")]
    [InlineData("БГДЖИЛЁ", -3, 1, "И")]
    [InlineData("БГДЖИЛЁ", 2, -1, "ДЖИЛ")]
    [InlineData("БГДЖИЛЁ", 4, -4, "")]
    [InlineData("БГДЖИЛЁ", -3, -1, "ИЛ")]
    [InlineData("БГДЖИЛЁ", 1, null, "ГДЖИЛЁ")]
    [InlineData("БГДЖИЛЁ", 1, 3, "ГДЖ")]
    [InlineData("БГДЖИЛЁ", 0, 4, "БГДЖ")]
    [InlineData("БГДЖИЛЁ", -1, 1, "Ё")]
    [InlineData("Б", 2, null, "")]
    [InlineData("A🚀B", 1, 1, "🚀")]
    [InlineData("🚀A", int.MinValue, int.MaxValue, "🚀A")]
    public void ExtractsCodePoints(string value, int start, int? length, string expected) =>
        Assert.Equal(expected, Str.Substr(value, start, length));
}
