using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// Pinned ValidationDateRuleTest, with native .NET date and offset coverage.
public sealed class DateRuleBuilderTests
{
    [Fact]
    public void FormatsPinnedTodayAndNowDeclarations()
    {
        Assert.Equal("date", new DateValidationRule().ToString());
        Assert.Equal("date_format:d/m/Y", new DateValidationRule().Format("d/m/Y").ToString());
        Assert.Equal("date|after:today", new DateValidationRule().AfterToday().ToString());
        Assert.Equal("date|after_or_equal:today", new DateValidationRule().TodayOrAfter().ToString());
        Assert.Equal("date|before:today", new DateValidationRule().BeforeToday().ToString());
        Assert.Equal("date|before_or_equal:today", new DateValidationRule().TodayOrBefore().ToString());
        Assert.Equal("date|after:now", new DateValidationRule().Future().ToString());
        Assert.Equal("date|after_or_equal:now", new DateValidationRule().NowOrFuture().ToString());
        Assert.Equal("date|before:now", new DateValidationRule().Past().ToString());
        Assert.Equal("date|before_or_equal:now", new DateValidationRule().NowOrPast().ToString());
    }

    [Fact]
    public void FormatsSpecificNativeAndStringBounds()
    {
        var date = new DateTime(2024, 1, 1);
        Assert.Equal("date|date_equals:2024-01-01", new DateValidationRule().EqualTo("2024-01-01").ToString());
        Assert.Equal("date_format:d/m/Y|date_equals:01/01/2024", new DateValidationRule().Format("d/m/Y").EqualTo(date).ToString());
        Assert.Equal("date|after:2024-01-01", new DateValidationRule().After(date).ToString());
        Assert.Equal("date_format:d/m/Y|after:01/01/2024", new DateValidationRule().Format("d/m/Y").After(date).ToString());
        Assert.Equal("date|before:2024-01-01", new DateValidationRule().Before(date).ToString());
        Assert.Equal("date_format:d/m/Y|before:01/01/2024", new DateValidationRule().Format("d/m/Y").Before(date).ToString());
        Assert.Equal("date|after_or_equal:2024-01-01", new DateValidationRule().AfterOrEqual(date).ToString());
        Assert.Equal("date_format:d/m/Y|after_or_equal:01/01/2024", new DateValidationRule().Format("d/m/Y").AfterOrEqual(date).ToString());
        Assert.Equal("date|before_or_equal:2024-01-01", new DateValidationRule().BeforeOrEqual(date).ToString());
        Assert.Equal("date_format:d/m/Y|before_or_equal:01/01/2024", new DateValidationRule().Format("d/m/Y").BeforeOrEqual(date).ToString());
        Assert.Equal("date|after:2024-01-01|before:2024-02-01", new DateValidationRule().Between(date, new DateOnly(2024, 2, 1)).ToString());
        Assert.Equal("date_format:d/m/Y|after:01/01/2024|before:01/02/2024", new DateValidationRule().Format("d/m/Y").Between(date, new DateOnly(2024, 2, 1)).ToString());
        Assert.Equal("date|after_or_equal:2024-01-01|before_or_equal:2024-02-01", new DateValidationRule().BetweenOrEqual("2024-01-01", "2024-02-01").ToString());
    }

    [Fact]
    public void CapturesBoundFormatAtAdditionAndKeepsDuplicateConstraints()
    {
        var rule = new DateValidationRule().After(new DateOnly(2024, 1, 1)).Format("d/m/Y").Before(new DateOnly(2024, 2, 1));
        Assert.Equal("date_format:d/m/Y|after:2024-01-01|before:01/02/2024", rule.ToString());
        Assert.Equal("date|before:today|before:today", new DateValidationRule().BeforeToday().BeforeToday().ToString());
        Assert.Equal("date_format:Y-m-d|after:2024-01-01", new DateValidationRule().Format("Y-m-d")
            .When(true, date => date.After("2024-01-01")).Unless(true, date => date.Before("2025-01-01")).ToString());
    }

    [Fact]
    public void NativeFormatterMatchesPhpOffsetFractionsAndCompositeFormats()
    {
        var value = new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.FromHours(2)).AddTicks(1234560);
        var format = "Y-m-d H:i:s.u e T O P p Z I c r U";
        Assert.Equal("date_format:" + format + "|after:2024-01-02 03:04:05.123456 +02:00 GMT+0200 +0200 +02:00 +02:00 7200 0 2024-01-02T03:04:05+02:00 Tue, 02 Jan 2024 03:04:05 +0200 1704157445",
            new DateValidationRule().Format(format).After(value).ToString());
        Assert.Equal("date_format:Y-m-d H:i:s e T|after:2024-01-02 03:04:05 UTC UTC",
            new DateValidationRule().Format("Y-m-d H:i:s e T").After(new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc)).ToString());
        Assert.Equal("date_format:Y-m-d\\TH:i:sP|after:2024-01-02T03:04:05+02:00",
            new DateValidationRule().Format(@"Y-m-d\TH:i:sP").After(value).ToString());
    }

    [Theory]
    [InlineData("e", "+02:00")]
    [InlineData("T", "GMT+0200")]
    [InlineData("O", "+0200")]
    [InlineData("P", "+02:00")]
    public void FixedOffsetNativeBoundsRoundTripThroughValidation(string token, string offset)
    {
        var bound = new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.FromHours(2));
        using var input = JsonDocument.Parse(JsonSerializer.Serialize(new { x = "2024-01-02 03:04:05 " + offset }));
        var rule = new DateValidationRule().Format("Y-m-d H:i:s " + token).EqualTo(bound);
        Assert.Equal(0, new JsonValidator(new Dictionary<string, string> { ["x"] = rule.ToString() }).Validate(input.RootElement).Count);
    }

    [Theory]
    [InlineData("e", "+0200")]
    [InlineData("T", "GMT+02:00")]
    [InlineData("T", "utc")]
    [InlineData("e", "-00:00")]
    [InlineData("T", "GMT-0000")]
    [InlineData("O", "-0000")]
    [InlineData("P", "-00:00")]
    public void FixedOffsetsRequirePhpCanonicalSpelling(string token, string zone)
    {
        using var input = JsonDocument.Parse(JsonSerializer.Serialize(new { x = "2024-01-02 " + zone }));
        Assert.True(new JsonValidator(new Dictionary<string, string> { ["x"] = "date_format:Y-m-d " + token }).Validate(input.RootElement).Has("x"));
    }

    [Theory]
    [InlineData("2024-01-01", true)]
    [InlineData("2024-01-15", true)]
    [InlineData("2024-02-01", true)]
    [InlineData("2023-12-31", false)]
    [InlineData("invalid", false)]
    public void DateDeclarationsComposeWithCalendarAndRangeValidation(string value, bool valid)
    {
        using var input = JsonDocument.Parse(JsonSerializer.Serialize(new { x = value }));
        var rule = new DateValidationRule().BetweenOrEqual(new DateOnly(2024, 1, 1), new DateOnly(2024, 2, 1));
        Assert.Equal(valid, new JsonValidator(new Dictionary<string, string> { ["x"] = rule.ToString() }).Validate(input.RootElement).Count == 0);
    }

    [Fact]
    public void FormatsAreInvariantAndInvalidRangesDoNotPartiallyMutateBuilder()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Assert.Equal("date_format:D, d M Y|after:Tue, 02 Jan 2024", new DateValidationRule().Format("D, d M Y").After(new DateOnly(2024, 1, 2)).ToString());
        }
        finally { CultureInfo.CurrentCulture = original; }
        var rule = new DateValidationRule();
        Assert.Throws<ArgumentException>(() => rule.Between(new DateOnly(2024, 1, 1), 123));
        Assert.Equal("date", rule.ToString());
        Assert.Throws<ArgumentNullException>(() => rule.Before((string)null!));
    }

    [Fact]
    public void FormattedStringRangesAndRelativeBuildersValidateAtRunTime()
    {
        using var slashDate = JsonDocument.Parse("{\"x\":\"2024/01/15\"}");
        var slash = new DateValidationRule().Between("2024/01/01", "2024/02/01").Format("Y/m/d");
        Assert.Equal(0, new JsonValidator(new Dictionary<string, string> { ["x"] = slash.ToString() }).Validate(slashDate.RootElement).Count);
        var tomorrow = new DateValidationRule().Format("Y-m-d").AfterToday();
        var validator = new JsonValidator(new Dictionary<string, string> { ["x"] = tomorrow.ToString() }, options => options.Clock = new FixedClock());
        using var today = JsonDocument.Parse("{\"x\":\"2024-01-01\"}");
        using var next = JsonDocument.Parse("{\"x\":\"2024-01-02\"}");
        Assert.True(validator.Validate(today.RootElement).Has("x"));
        Assert.Equal(0, validator.Validate(next.RootElement).Count);
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
    }
}
