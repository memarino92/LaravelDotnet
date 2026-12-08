using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class CompactNumberTests
{
    [Theory]
    [InlineData(1d, 0, null, "1", "1")]
    [InlineData(1d, 2, null, "1.00", "1.00")]
    [InlineData(10d, 0, null, "10", "10")]
    [InlineData(100d, 0, null, "100", "100")]
    [InlineData(1000d, 0, null, "1 thousand", "1K")]
    [InlineData(1000d, 2, null, "1.00 thousand", "1.00K")]
    [InlineData(1000d, 0, 2, "1 thousand", "1K")]
    [InlineData(1230d, 0, null, "1 thousand", "1K")]
    [InlineData(1230d, 0, 1, "1.2 thousand", "1.2K")]
    [InlineData(1000000d, 0, null, "1 million", "1M")]
    [InlineData(1000000000d, 0, null, "1 billion", "1B")]
    [InlineData(1000000000000d, 0, null, "1 trillion", "1T")]
    [InlineData(1000000000000000d, 0, null, "1 quadrillion", "1Q")]
    [InlineData(1000000000000000000d, 0, null, "1 thousand quadrillion", "1KQ")]
    [InlineData(123d, 0, null, "123", "123")]
    [InlineData(1234d, 0, null, "1 thousand", "1K")]
    [InlineData(1234d, 2, null, "1.23 thousand", "1.23K")]
    [InlineData(12345d, 0, null, "12 thousand", "12K")]
    [InlineData(1234567d, 0, null, "1 million", "1M")]
    [InlineData(1234567890d, 0, null, "1 billion", "1B")]
    [InlineData(1234567890123d, 0, null, "1 trillion", "1T")]
    [InlineData(1234567890123d, 2, null, "1.23 trillion", "1.23T")]
    [InlineData(1234567890123456d, 0, null, "1 quadrillion", "1Q")]
    [InlineData(1234567890123456789d, 2, null, "1.23 thousand quadrillion", "1.23KQ")]
    [InlineData(489939d, 0, null, "490 thousand", "490K")]
    [InlineData(489939d, 4, null, "489.9390 thousand", "489.9390K")]
    [InlineData(500000000d, 5, null, "500.00000 million", "500.00000M")]
    [InlineData(1000000000000000000000d, 0, null, "1 million quadrillion", "1MQ")]
    [InlineData(1000000000000000000000000d, 0, null, "1 billion quadrillion", "1BQ")]
    [InlineData(1000000000000000000000000000d, 0, null, "1 trillion quadrillion", "1TQ")]
    [InlineData(1000000000000000000000000000000d, 0, null, "1 quadrillion quadrillion", "1QQ")]
    [InlineData(1000000000000000000000000000000000d, 0, null, "1 thousand quadrillion quadrillion", "1KQQ")]
    [InlineData(0d, 0, null, "0", "0")]
    [InlineData(0d, 2, null, "0.00", "0.00")]
    [InlineData(-1d, 0, null, "-1", "-1")]
    [InlineData(-1d, 2, null, "-1.00", "-1.00")]
    [InlineData(-10d, 0, null, "-10", "-10")]
    [InlineData(-100d, 0, null, "-100", "-100")]
    [InlineData(-1000d, 0, null, "-1 thousand", "-1K")]
    [InlineData(-1234d, 2, null, "-1.23 thousand", "-1.23K")]
    [InlineData(-1234d, 0, 1, "-1.2 thousand", "-1.2K")]
    [InlineData(-1000000d, 0, null, "-1 million", "-1M")]
    [InlineData(-1000000000d, 0, null, "-1 billion", "-1B")]
    [InlineData(-1000000000000d, 0, null, "-1 trillion", "-1T")]
    [InlineData(-1100000000000d, 0, 1, "-1.1 trillion", "-1.1T")]
    [InlineData(-1000000000000000d, 0, null, "-1 quadrillion", "-1Q")]
    [InlineData(-1000000000000000000d, 0, null, "-1 thousand quadrillion", "-1KQ")]
    [InlineData(-0.4d, 0, null, "0", "0")]
    [InlineData(-0.05d, 0, null, "0", "0")]
    [InlineData(-0.4999d, 0, null, "0", null)]
    [InlineData(-0.4d, 2, null, "-0.40", null)]
    [InlineData(0.005d, 0, null, "0", "0")]
    [InlineData(0.001d, 0, null, "0", "0")]
    [InlineData(0.009d, 0, null, "0", null)]
    [InlineData(-0.005d, 0, null, "0", "0")]
    [InlineData(0.005d, 3, null, "0.005", "0.005")]
    [InlineData(-0.005d, 3, null, "-0.005", null)]
    [InlineData(999499d, 0, null, "999 thousand", "999K")]
    [InlineData(999500d, 0, null, "1 million", "1M")]
    [InlineData(999999d, 0, null, "1 million", "1M")]
    [InlineData(double.PositiveInfinity, 0, null, "∞", "∞")]
    [InlineData(double.NegativeInfinity, 0, null, "-∞", "-∞")]
    [InlineData(double.NaN, 0, null, "NaN", "NaN")]
    [InlineData(999500000d, 0, null, null, "1B")]
    [InlineData(999999999d, 0, null, null, "1B")]
    public void FormatsCompactNumbers(double value, int precision, int? maxPrecision, string? longForm, string? shortForm)
    {
        if (longForm is not null) Assert.Equal(longForm, Number.ForHumans(value, precision, maxPrecision));
        if (shortForm is not null) Assert.Equal(shortForm, Number.Abbreviate(value, precision, maxPrecision));
    }

    [Theory]
    [InlineData("de")]
    [InlineData("fr")]
    public void PromotesRoundedValuesWithLocaleSpecificSeparators(string locale)
    {
        var previous = Number.DefaultLocale;
        try
        {
            Number.UseLocale(locale);
            Assert.Equal("1M", Number.Abbreviate(999500));
        }
        finally
        {
            Number.UseLocale(previous);
        }
    }
}
