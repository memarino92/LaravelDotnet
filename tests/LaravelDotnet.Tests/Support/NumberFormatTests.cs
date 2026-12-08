using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Support;

public class NumberFormatTests
{
    [Fact]
    public void TrimReturnsIntegersForWholeNumbersAndPreservesOtherDoubles()
    {
        Assert.Equal(12L, Number.Trim(12));
        Assert.Equal(120L, Number.Trim(120));
        Assert.Equal(long.MaxValue, Number.Trim(long.MaxValue));
        Assert.Equal(12L, Assert.IsType<long>(Number.Trim(12.0)));
        Assert.Equal(0L, Assert.IsType<long>(Number.Trim(-0.0)));
        foreach (var number in new[] { 12.3, 12.30, 12.3456789, 12.34567890000, 1e30,
            double.PositiveInfinity, double.NegativeInfinity })
            Assert.Equal(number, Assert.IsType<double>(Number.Trim(number)));
        Assert.True(double.IsNaN(Assert.IsType<double>(Number.Trim(double.NaN))));
    }

    [Fact]
    public async Task ScopedDefaultsRestoreTheCallerAndFlowThroughAsyncCallbacks()
    {
        Assert.Equal("USD", Number.DefaultCurrency);
        var pending = Number.WithLocale("de", () => Number.WithCurrency("EUR", async () =>
        {
            await Task.Yield();
            Assert.Equal("1M", Number.Abbreviate(999500));
            Assert.Equal("de", Number.DefaultLocale);
            Assert.Equal("EUR", Number.DefaultCurrency);
            Assert.Equal("GBP", Number.WithCurrency("GBP", () => Number.DefaultCurrency));
            return Number.DefaultCurrency;
        }));
        Assert.Equal("en", Number.DefaultLocale);
        Assert.Equal("USD", Number.DefaultCurrency);
        Assert.Equal("EUR", await pending);
    }

    [Fact]
    public void ScopedDefaultsRestoreCustomValuesWhenCallbackThrows()
    {
        Number.UseCurrency("CAD");
        Number.UseLocale("fr");
        Assert.Throws<InvalidOperationException>(() => Number.WithCurrency("EUR", () =>
            Number.WithLocale<string>("de", () => throw new InvalidOperationException())));
        Assert.Equal("CAD", Number.DefaultCurrency);
        Assert.Equal("fr", Number.DefaultLocale);
    }

    [Fact]
    public void FormatsPercentagePointsWithFixedOrMaximumPrecision()
    {
        Assert.Equal("0%", Number.Percentage(0, precision: 0));
        Assert.Equal("0%", Number.Percentage(0));
        Assert.Equal("1%", Number.Percentage(1));
        Assert.Equal("10.00%", Number.Percentage(10, precision: 2));
        Assert.Equal("100%", Number.Percentage(100));
        Assert.Equal("100.00%", Number.Percentage(100, precision: 2));
        Assert.Equal("100.123%", Number.Percentage(100.1234, maxPrecision: 3));
        Assert.Equal("300%", Number.Percentage(300));
        Assert.Equal("1,000%", Number.Percentage(1000));
        Assert.Equal("2%", Number.Percentage(1.75));
        Assert.Equal("1.75%", Number.Percentage(1.75, precision: 2));
        Assert.Equal("1.750%", Number.Percentage(1.75, precision: 3));
        Assert.Equal("0%", Number.Percentage(0.12345));
        Assert.Equal("0.00%", Number.Percentage(0, precision: 2));
        Assert.Equal("0.12%", Number.Percentage(0.12345, precision: 2));
        Assert.Equal("0.1235%", Number.Percentage(0.12345, precision: 4));
        Assert.Equal("0%", Number.Percentage(-0.4));
        Assert.Equal("0.0%", Number.Percentage(-0.04, precision: 1));
        Assert.Equal("-0.4%", Number.Percentage(-0.4, precision: 1));
        Assert.Equal("-5%", Number.Percentage(-5));
        Assert.Equal("1.25%", Number.Percentage(1.25, precision: 5, maxPrecision: 3));
        Assert.Equal(0.125m.ToString("P1", System.Globalization.CultureInfo.GetCultureInfo("de")),
            Number.Percentage(12.5, precision: 1, locale: "de"));
    }

    [Fact]
    public void FormatsFileSizesInBinaryStepsUpToYottabytes()
    {
        Assert.Equal("0 B", Number.FileSize(0));
        Assert.Equal("0.00 B", Number.FileSize(0, precision: 2));
        Assert.Equal("1 B", Number.FileSize(1));
        Assert.Equal("1 KB", Number.FileSize(1024));
        Assert.Equal("2 KB", Number.FileSize(2048));
        Assert.Equal("2.00 KB", Number.FileSize(2048, precision: 2));
        Assert.Equal("1.23 KB", Number.FileSize(1264, precision: 2));
        Assert.Equal("1.234 KB", Number.FileSize(1264.12345, maxPrecision: 3));
        Assert.Equal("1.234 KB", Number.FileSize(1264, 3));
        Assert.Equal("5 GB", Number.FileSize(1024d * 1024 * 1024 * 5));
        Assert.Equal("10 TB", Number.FileSize((Math.Pow(1024, 4)) * 10));
        Assert.Equal("10 PB", Number.FileSize((Math.Pow(1024, 5)) * 10));
        Assert.Equal("1 ZB", Number.FileSize(Math.Pow(1024, 7)));
        Assert.Equal("1 YB", Number.FileSize(Math.Pow(1024, 8)));
        Assert.Equal("1,024 YB", Number.FileSize(Math.Pow(1024, 9)));
        Assert.Equal("-1 B", Number.FileSize(-1));
        Assert.Equal("-2 KB", Number.FileSize(-2048));
        Assert.Equal("-2.00 KB", Number.FileSize(-2048, precision: 2));
        Assert.Equal("-1.23 KB", Number.FileSize(-1264, precision: 2));
        Assert.Equal("-5 GB", Number.FileSize(-1024d * 1024 * 1024 * 5));
        Assert.Equal("∞ B", Number.FileSize(double.PositiveInfinity));
        Assert.Equal("-∞ B", Number.FileSize(double.NegativeInfinity));
        Assert.Equal("NaN B", Number.FileSize(double.NaN));
        Assert.Equal("921.60 B", Number.FileSize(921.6, precision: 2));
        Assert.Equal("0.90 KB", Number.FileSize(922, precision: 2));
    }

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
