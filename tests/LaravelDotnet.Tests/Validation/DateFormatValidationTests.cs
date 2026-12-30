using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// Pinned ValidationValidatorTest::testValidateDateAndFormat, plus calendar/round-trip regressions.
public sealed class DateFormatValidationTests
{
    [Theory]
    [InlineData("2000-01-01", "Y-m-d", true)]
    [InlineData("01/01/2001", "Y-m-d", false)]
    [InlineData("22000-01-01", "Y-m-d", false)]
    [InlineData("00-01-01", "Y-m-d", false)]
    [InlineData("Contain null bytes \0", "Y-m-d", false)]
    [InlineData("2013-02", "Y-m", true)]
    [InlineData("2000-01-01T00:00:00Atlantic/Azores", @"Y-m-d\TH:i:se", true)]
    [InlineData("2000-01-01T00:00:00Z", @"Y-m-d\TH:i:sT", true)]
    [InlineData("2000-01-01T00:00:00+0000", @"Y-m-d\TH:i:sO", true)]
    [InlineData("2000-01-01T00:00:00+00:30", @"Y-m-d\TH:i:sP", true)]
    [InlineData("2000-01-01 17:43:59", "Y-m-d H:i:s", true)]
    [InlineData("2000-01-01 17:43:59", "H:i:s", false)]
    [InlineData("2000-01-01 17:43:59", "Y-m-d H:i:s,H:i:s", true)]
    [InlineData("17:43:59", "Y-m-d H:i:s,H:i:s", true)]
    [InlineData("17:43:59", "H:i:s", true)]
    [InlineData("17:43:59", "H:i", false)]
    [InlineData("17:43", "H:i", true)]
    [InlineData("2024-02-29", "Y-m-d", true)]
    [InlineData("2023-02-29", "Y-m-d", false)]
    [InlineData("2024-04-31", "Y-m-d", false)]
    [InlineData("2024-1-1", "Y-m-d", false)]
    [InlineData("2024-1-1", "Y-n-j", true)]
    [InlineData("2024-01-01", "Y-n-j", false)]
    [InlineData("17:60:00", "H:i:s", false)]
    [InlineData("24:00:00", "H:i:s", false)]
    [InlineData("12:34:59.123456", "H:i:s.u", true)]
    [InlineData("12:34:59.123", "H:i:s.u", false)]
    [InlineData("12:34:59.123", "H:i:s.v", true)]
    [InlineData("01:30 pm", "h:i a", true)]
    [InlineData("1:30 PM", "g:i A", true)]
    [InlineData("13:30 PM", "h:i A", false)]
    [InlineData("2024 February 29", "Y F d", true)]
    [InlineData("Thu, 29 Feb 2024", "\"D, d M Y\"", true)]
    [InlineData("Fri, 29 Feb 2024", "\"D, d M Y\"", false)]
    [InlineData("69-12-31", "y-m-d", true)]
    [InlineData("Mon", "D", true)]
    [InlineData("Monday", "l", true)]
    [InlineData("29/02", "d/m", false)]
    [InlineData("2000-01-01T00:00:00Unknown/Zone", @"Y-m-d\TH:i:se", false)]
    [InlineData("2000-01-01T00:00:00UNKNOWN", @"Y-m-d\TH:i:sT", false)]
    [InlineData("2000-01-01T00:00:00+00:60", @"Y-m-d\TH:i:sP", false)]
    [InlineData("2000-01-01\n", "Y-m-d", false)]
    public void MatchesPhpFormatAndRoundTrip(string value, string format, bool valid)
    {
        using var input = JsonDocument.Parse(JsonSerializer.Serialize(new { x = value }));
        Assert.Equal(valid, Validator(format).Validate(input.RootElement).Count == 0);
    }

    [Theory]
    [InlineData("[\"Not\",\"a\",\"date\"]", false)]
    [InlineData("{}", false)]
    [InlineData("true", false)]
    [InlineData("null", false)]
    [InlineData("2000", true)]
    public void RequiresStringOrNumericInput(string value, bool valid)
    {
        using var input = JsonDocument.Parse("{\"x\":" + value + "}");
        Assert.Equal(valid, Validator("Y").Validate(input.RootElement).Count == 0);
    }

    [Theory]
    [InlineData("date_format")]
    [InlineData("date_format:")]
    [InlineData("date_format:Y-m-d\\")]
    [InlineData("date_format:W")]
    [InlineData("date_format:Y-m-d e O")]
    public void RejectsMissingOrUnsupportedFormatConfiguration(string rule) =>
        Assert.Throws<ArgumentException>(() => new JsonValidator(new Dictionary<string, string> { ["x"] = rule }));

    [Fact]
    public void FormatsCustomMessagesAndHonorsNullableMissing()
    {
        using var input = JsonDocument.Parse("{\"x\":\"wrong\"}");
        var defaultErrors = Validator("Y-m-d,H:i:s").Validate(input.RootElement);
        Assert.Equal("The x field must match the format Y-m-d, H:i:s.", defaultErrors.First("x"));
        var custom = new JsonValidator(new Dictionary<string, string> { ["x"] = "date_format:Y-m-d,H:i:s" }, options =>
        {
            options.Attributes["x"] = "appointment";
            options.Messages["date_format"] = "Use :format for :attribute.";
        });
        Assert.Equal("Use Y-m-d, H:i:s for appointment.", custom.Validate(input.RootElement).First("x"));
        var replaced = new JsonValidator(new Dictionary<string, string> { ["x"] = "date_format:Y-m-d" }, options =>
            options.Replacers["date_format"] = context => context.Message.Replace(":format", "ISO date", StringComparison.Ordinal));
        Assert.Equal("The x field must match the format ISO date.", replaced.Validate(input.RootElement).First("x"));
        using var nullable = JsonDocument.Parse("{\"x\":null}");
        Assert.Equal(0, new JsonValidator(new Dictionary<string, string> { ["x"] = "nullable|date_format:Y-m-d", ["missing"] = "date_format:Y-m-d" })
            .Validate(nullable.RootElement).Count);
    }

    [Fact]
    public void UnixFormatsUseUtcAndDoNotReadRelativeClock()
    {
        using var input = JsonDocument.Parse("{\"x\":0}");
        var validator = new JsonValidator(new Dictionary<string, string> { ["x"] = "date_format:U|date_equals:0" }, options =>
        {
            options.TimeZone = TimeZoneInfo.CreateCustomTimeZone("test/+02", TimeSpan.FromHours(2), "test", "test");
            options.Clock = new UnavailableClock();
        });
        Assert.Equal(0, validator.Validate(input.RootElement).Count);
    }

    [Fact]
    public void FractionalUnixBoundsAndOrdinalDatesComposeWithBuildersAndComparisons()
    {
        var instant = new DateTimeOffset(2024, 1, 2, 3, 4, 5, TimeSpan.FromHours(2)).AddTicks(1234560);
        var rule = new DateValidationRule().Format("U.u").EqualTo(instant);
        Assert.Equal("date_format:U.u|date_equals:1704157445.123456", rule.ToString());
        using var unix = JsonDocument.Parse("{\"x\":\"1704157445.123456\"}");
        Assert.Equal(0, new JsonValidator(new Dictionary<string, string> { ["x"] = rule.ToString() }).Validate(unix.RootElement).Count);
        using var ordinal = JsonDocument.Parse("{\"x\":\"2024-59\"}");
        Assert.Equal(0, new JsonValidator(new Dictionary<string, string> { ["x"] = "date_format:Y-z|before:2024-60|date_equals:2024-02-29" })
            .Validate(ordinal.RootElement).Count);
    }

    [Fact]
    public void ZuluOffsetBoundsAndSignedYearsRoundTrip()
    {
        var bound = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var rule = new DateValidationRule().Format(@"Y-m-d\TH:i:sp").EqualTo(bound);
        using var input = JsonDocument.Parse("{\"x\":\"2000-01-01T00:00:00Z\"}");
        Assert.Equal(0, new JsonValidator(new Dictionary<string, string> { ["x"] = rule.ToString() }).Validate(input.RootElement).Count);
        using var year = JsonDocument.Parse("{\"x\":\"+0001\"}");
        Assert.Equal(0, new JsonValidator(new Dictionary<string, string> { ["x"] = "date_format:X|date_equals:0001" }).Validate(year.RootElement).Count);
    }

    private sealed class UnavailableClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => throw new InvalidOperationException("Absolute dates do not need a clock.");
    }

    private static JsonValidator Validator(string format) => new(new Dictionary<string, string> { ["x"] = "date_format:" + format });
}
