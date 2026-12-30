using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class DateValidationTests
{
    public static IEnumerable<object[]> LaravelCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "date-validation.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray())
        {
            index++;
            // Native DateTime objects are retained in the fixture for a future typed-value validation API.
            if (row.GetProperty("nativeDates").GetBoolean()) continue;
            yield return [index, row.GetProperty("source").GetString()!, row.GetProperty("input").GetRawText(),
                row.GetProperty("rules").GetRawText(), row.GetProperty("valid").GetBoolean()];
        }
    }

    [Theory]
    [MemberData(nameof(LaravelCases))]
    public void MatchesPinnedLaravelDateAssertions(int caseNumber, string source, string input, string declarations, bool valid)
    {
        var rules = JsonSerializer.Deserialize<Dictionary<string, string>>(declarations)!;
        using var document = JsonDocument.Parse(input);
        var validator = new JsonValidator(rules, options => options.Clock = new FrozenClock(DateTimeOffset.Parse("2018-01-01T00:00:00Z")));
        Assert.True(valid == (validator.Validate(document.RootElement).Count == 0), $"Laravel case {caseNumber}, {source}: {input} / {declarations}");
    }

    [Fact]
    public void BindsWildcardAndEscapedReferencesAndUsesEachFieldsFormat()
    {
        using var input = JsonDocument.Parse("""{"ranges":[{"from":"2020-08-05","to":"2020-06-08"},{"from":"2020-08-07","to":"2020-06-08"}],"start.date":"01/01/2000","end":"02/01/2000"}""");
        var validator = new JsonValidator(new Dictionary<string, string>
        {
            ["ranges.*.from"] = "date_format:Y-m-d|before:ranges.*.to",
            ["ranges.*.to"] = "date_format:Y-d-m",
            [@"start\.date"] = "date_format:d/m/Y",
            ["end"] = @"date_format:d/m/Y|after:start\.date"
        });
        var errors = validator.Validate(input.RootElement);
        Assert.Equal(new[] { "ranges.1.from" }, errors.ToDictionary().Keys);
        Assert.Equal("The ranges.1.from field must be a date before ranges.1.to.", errors.First());
    }

    [Fact]
    public void SnapshotsConfigurationAndReadsClockOncePerRun()
    {
        var clock = new AdvancingClock(DateTimeOffset.Parse("2018-01-01T00:00:00Z"));
        JsonValidationOptions? captured = null;
        var validator = new JsonValidator(new Dictionary<string, string> { ["x"] = "date_equals:today|after:yesterday|before:tomorrow" }, options =>
        {
            captured = options;
            options.Clock = clock;
        });
        captured!.Clock = new FrozenClock(DateTimeOffset.Parse("2030-01-01T00:00:00Z"));
        using var input = JsonDocument.Parse("{\"x\":\"2018-01-01\"}");
        Assert.Equal(0, validator.Validate(input.RootElement).Count);
        Assert.Equal(1, clock.Reads);
        Assert.True(validator.Validate(input.RootElement).Has("x"));
        Assert.Equal(2, clock.Reads);
    }

    [Fact]
    public void RelativeCalendarBoundariesUseConfiguredTimezone()
    {
        using var input = JsonDocument.Parse("{\"x\":\"2018-01-02\"}");
        var validator = new JsonValidator(new Dictionary<string, string> { ["x"] = "date_equals:today|after:yesterday|before:tomorrow" }, options =>
        {
            options.Clock = new FrozenClock(DateTimeOffset.Parse("2018-01-01T23:00:00Z"));
            options.TimeZone = TimeZoneInfo.CreateCustomTimeZone("test/+02", TimeSpan.FromHours(2), "test", "test");
        });
        Assert.Equal(0, validator.Validate(input.RootElement).Count);
    }

    [Fact]
    public void DateMessagesAndReplacersReceiveBoundLabelsAndParameters()
    {
        using var input = JsonDocument.Parse("{\"start\":\"2024-01-02\",\"end\":\"2024-01-01\"}");
        var validator = new JsonValidator(new Dictionary<string, string> { ["end"] = "after:start" }, options =>
        {
            options.Attributes["start"] = "starting time";
            options.Attributes["end"] = "ending time";
            options.Messages["after"] = ":attribute must follow :date.";
        });
        Assert.Equal("ending time must follow starting time.", validator.Validate(input.RootElement).First("end"));
        var replaced = new JsonValidator(new Dictionary<string, string> { ["end"] = "after:start" }, options =>
            options.Replacers["after"] = context =>
            {
                Assert.Equal(new[] { "start" }, context.Parameters);
                return context.Message.Replace(":date", "the start", StringComparison.Ordinal);
            });
        Assert.Equal("The end field must be a date after the start.", replaced.Validate(input.RootElement).First("end"));
    }

    [Theory]
    [InlineData("2024-02-29", true)]
    [InlineData("2023-02-29", false)]
    [InlineData("today", false)]
    [InlineData("17:44", false)]
    [InlineData("2024-01", true)]
    [InlineData("January 1, 2000", true)]
    public void DateRequiresValidCalendarComponents(string value, bool valid)
    {
        using var input = JsonDocument.Parse(JsonSerializer.Serialize(new { x = value }));
        var errors = new JsonValidator(new Dictionary<string, string> { ["x"] = "date" }).Validate(input.RootElement);
        Assert.Equal(valid, errors.Count == 0);
        if (!valid) Assert.Equal("The x field must be a valid date.", errors.First("x"));
    }

    [Theory]
    [InlineData("before")]
    [InlineData("after")]
    [InlineData("before_or_equal")]
    [InlineData("after_or_equal")]
    [InlineData("date_equals")]
    public void ComparisonsRequireParameters(string rule) =>
        Assert.Throws<ArgumentException>(() => new JsonValidator(new Dictionary<string, string> { ["x"] = rule }));

    [Fact]
    public void FractionalSecondsBeforeEpochAreFlooredForUnformattedComparisons()
    {
        using var input = JsonDocument.Parse("{\"x\":\"1969-12-31 23:59:59.900000\"}");
        Assert.Equal(0, new JsonValidator(new Dictionary<string, string> { ["x"] = "date_equals:1969-12-31 23:59:59.100000" }).Validate(input.RootElement).Count);
    }

    private sealed class FrozenClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class AdvancingClock(DateTimeOffset start) : TimeProvider
    {
        public int Reads { get; private set; }
        public override DateTimeOffset GetUtcNow() => start.AddDays(Reads++);
    }
}
