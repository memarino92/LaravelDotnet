using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class NumberFormatTests
{
    [Fact]
    public void FormatsNumbersWithFixedOrMaximumPrecisionAndLocale()
    {
        Assert.Equal("0", Number.Format(0));
        Assert.Equal("0", Number.Format(0.0));
        Assert.Equal("0", Number.Format(0.00));
        Assert.Equal("1", Number.Format(1));
        Assert.Equal("10", Number.Format(10));
        Assert.Equal("25", Number.Format(25));
        Assert.Equal("100", Number.Format(100));
        Assert.Equal("100,000", Number.Format(100000));
        Assert.Equal("100,000.00", Number.Format(100000, precision: 2));
        Assert.Equal("100,000.12", Number.Format(100000.123, precision: 2));
        Assert.Equal("100,000.123", Number.Format(100000.1234, maxPrecision: 3));
        Assert.Equal("100,000.124", Number.Format(100000.1236, maxPrecision: 3));
        Assert.Equal("123,456,789", Number.Format(123456789));
        Assert.Equal("-1", Number.Format(-1));
        Assert.Equal("-10", Number.Format(-10));
        Assert.Equal("-25", Number.Format(-25));
        Assert.Equal("0.2", Number.Format(0.2));
        Assert.Equal("0.20", Number.Format(0.2, precision: 2));
        Assert.Equal("0.123", Number.Format(0.1234, maxPrecision: 3));
        Assert.Equal("1.23", Number.Format(1.23));
        Assert.Equal("-1.23", Number.Format(-1.23));
        Assert.Equal("123.456", Number.Format(123.456));
        Assert.Equal("∞", Number.Format(double.PositiveInfinity));
        Assert.Equal("NaN", Number.Format(double.NaN));
        Assert.Equal("0", Number.Format(-0.0));
        Assert.Equal("0", Number.Format(-0.4, precision: 0));
        Assert.Equal("0.0", Number.Format(-0.04, precision: 1));
        Assert.Equal("-0.1", Number.Format(-0.06, precision: 1));
        Assert.Equal("123,456,789", Number.Format(123456789, locale: "en"));
        Assert.Equal("123.456.789", Number.Format(123456789, locale: "de"));
        Assert.Equal("123 456 789", Number.Format(123456789, locale: "fr"));
        Assert.Equal("123 456 789", Number.Format(123456789, locale: "ru"));
        Assert.Equal("123 456 789", Number.Format(123456789, locale: "sv"));
        Assert.Equal("9,223,372,036,854,775,807", Number.Format(long.MaxValue));
    }

    [Fact]
    public void UsesTheCurrentLocaleUnlessOverridden()
    {
        Assert.Equal("en", Number.DefaultLocale);
        try
        {
            Number.UseLocale("de");
            Assert.Equal("123.456.789", Number.Format(123456789));
            Assert.Equal("123,456,789", Number.Format(123456789, locale: "en"));
        }
        finally
        {
            Number.UseLocale("en");
        }
    }
}
