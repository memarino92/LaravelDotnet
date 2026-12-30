using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeDateComparisonValidationTests
{
    [Fact]
    public void RelativeComparisonsSnapshotConfigurationAndReadTheClockOncePerRun()
    {
        var clock = new CountingClock(new DateTimeOffset(2024, 1, 1, 23, 0, 0, TimeSpan.Zero));
        FileValidationOptions? configuration = null;
        var validator = new FileValidator(new Dictionary<string, string>
        { ["day"] = "date_equals:today", ["point"] = "after:today|before:tomorrow" }, options =>
        {
            configuration = options; options.Clock = clock;
            options.TimeZone = TimeZoneInfo.CreateCustomTimeZone("test-plus-two", TimeSpan.FromHours(2), "test-plus-two", "test-plus-two");
        });
        configuration!.Clock = new CountingClock(DateTimeOffset.MinValue); configuration.TimeZone = TimeZoneInfo.Utc;
        var input = new Dictionary<string, object?> { ["day"] = new DateOnly(2024, 1, 2), ["point"] = new DateTime(2024, 1, 2, 3, 0, 0, DateTimeKind.Unspecified) };
        for (var run = 1; run <= 2; run++)
        {
            Assert.Equal(0, validator.Validate(input).Count);
            Assert.Equal(run, clock.Reads);
        }
        Assert.Throws<ArgumentException>(() => new FileValidator(new Dictionary<string, string>(), options => options.Clock = null!));
        Assert.Throws<ArgumentException>(() => new FileValidator(new Dictionary<string, string>(), options => options.TimeZone = null!));
    }

    [Theory]
    [InlineData("date_equals:other")]
    [InlineData("before:other")]
    [InlineData("after:other")]
    public void ComparisonsNeverCastStringableValues(string rule)
    {
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = rule });
        Assert.Equal(1, validator.Validate(new Dictionary<string, object?> { ["x"] = new UnreadableDate(), ["other"] = "2000-01-01" }).Count);
    }

    [Fact]
    public void ReplacersReceiveBoundOrderingParametersAndRawEqualityParameters()
    {
        var calls = 0;
        var validator = new FileValidator(new Dictionary<string, string> { ["rows.*.x"] = "before:rows.*.other,ignored|date_equals:rows.*.other" }, options =>
        {
            options.Replacers["before"] = context =>
            {
                Assert.Equal(new string?[] { "rows.0.other", "ignored" }, context.Parameters); calls++; return "Ordering failed.";
            };
            options.Replacers["date_equals"] = context =>
            {
                Assert.Equal(new string?[] { "rows.*.other" }, context.Parameters); calls++; return "Equality failed.";
            };
        });
        var errors = validator.Validate(new Dictionary<string, object?> { ["rows"] = new[] { new Dictionary<string, object?> { ["x"] = "2000-01-01", ["other"] = "2000-01-01" } } });
        Assert.Equal(new[] { "Ordering failed.", "Equality failed." }, errors.All());
        Assert.Equal(2, calls);
    }

    [Fact]
    public void JsonSharesPinnedReferenceAndMessageEdgeCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-date-comparisons.json")));
        var count = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray().Where(row => row.GetProperty("source").GetString() is "nativeDateComparisonEmptyParameters" or "nativeDateComparisonWildcardFormats" or "nativeDateComparisonLiteralMessages" or "nativeDateEqualsReferences"))
        {
            var validator = new JsonValidator(JsonSerializer.Deserialize<Dictionary<string, string>>(row.GetProperty("rules"))!, options =>
            {
                options.Clock = new CountingClock(DateTimeOffset.Parse(row.GetProperty("now").GetString()!, System.Globalization.CultureInfo.InvariantCulture));
                foreach (var item in row.GetProperty("templates").EnumerateObject()) options.Messages[item.Name] = item.Value.GetString()!;
                if (row.TryGetProperty("customMessages", out var messages) && messages.ValueKind == JsonValueKind.Object) foreach (var item in messages.EnumerateObject()) options.Messages[item.Name] = item.Value.GetString()!;
                if (row.TryGetProperty("attributes", out var attributes) && attributes.ValueKind == JsonValueKind.Object) foreach (var item in attributes.EnumerateObject()) options.Attributes[item.Name] = item.Value.GetString()!;
                if (row.TryGetProperty("values", out var values)) foreach (var item in values.EnumerateObject()) options.Values[item.Name] = item.Value.EnumerateObject().ToDictionary(alias => alias.Name, alias => alias.Value.GetString()!);
            });
            Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), validator.Validate(row.GetProperty("input")).All()); count++;
        }
        Assert.Equal(52, count);
    }

    private sealed class CountingClock(DateTimeOffset now) : TimeProvider
    {
        public int Reads { get; private set; }
        public override DateTimeOffset GetUtcNow() { Reads++; return now; }
    }
    private sealed class UnreadableDate
    {
        public string Unreadable => throw new InvalidOperationException("Projection must not inspect properties.");
        public override string ToString() => throw new InvalidOperationException("Comparisons must not cast objects.");
    }
}
