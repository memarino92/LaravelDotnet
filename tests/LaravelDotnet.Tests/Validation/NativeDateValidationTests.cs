using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeDateValidationTests
{
    [Fact]
    public void NativeDateObjectsPassCalendarValidationAndFailFormattedTextValidation()
    {
        var calendar = new FileValidator(new Dictionary<string, string> { ["x"] = "date" });
        var format = new FileValidator(new Dictionary<string, string> { ["x"] = "date_format:Y-m-d" });
        foreach (var value in new object[] { new DateOnly(2024, 2, 29), new DateTime(2024, 2, 29, 12, 30, 0, DateTimeKind.Utc), new DateTimeOffset(2024, 2, 29, 12, 30, 0, TimeSpan.FromHours(9)) })
        {
            var input = new Dictionary<string, object?> { ["x"] = value };
            Assert.Equal(0, calendar.Validate(input).Count);
            Assert.Equal("The x field must match the format Y-m-d.", format.Validate(input).First("x"));
        }
        Assert.Equal(1, calendar.Validate(new Dictionary<string, object?> { ["x"] = new TimeOnly(12, 30) }).Count);
    }

    [Theory]
    [InlineData("date")]
    [InlineData("date_format:Y-m-d")]
    public void DateRulesDoNotCastStringableObjects(string rule)
    {
        var validator = new FileValidator(new Dictionary<string, string> { ["x"] = rule });
        Assert.Equal(1, validator.Validate(new Dictionary<string, object?> { ["x"] = new UnreadableDate() }).Count);
    }

    [Fact]
    public void FormatMessagesUseTheFirstChoiceAndReplacersRetainAllChoices()
    {
        var rules = new Dictionary<string, string> { ["x"] = "date_format:Y-m-d,H:i:s" };
        var input = new Dictionary<string, object?> { ["x"] = "bad" };
        Assert.Equal("The x field must match the format Y-m-d.", new FileValidator(rules).Validate(input).First("x"));
        var validator = new FileValidator(rules, options => options.Replacers["date_format"] = context =>
        {
            Assert.Equal(new[] { "Y-m-d", "H:i:s" }, context.Parameters);
            return context.Message.Replace(":format", context.Parameters[0], StringComparison.Ordinal);
        });
        Assert.Equal("The x field must match the format Y-m-d.", validator.Validate(input).First("x"));
        var quoted = new FileValidator(new Dictionary<string, string> { ["x"] = "date_format:" + (char)34 + "Y,m,d" + (char)34 });
        Assert.Equal(0, quoted.Validate(new Dictionary<string, object?> { ["x"] = "2024,02,29" }).Count);
        Assert.Equal("The x field must match the format Y,m,d.", quoted.Validate(input).First("x"));
    }

    [Fact]
    public void SharedJsonCalendarAndFormatEdgesMatchThePinnedReference()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-dates.json")));
        var count = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray().Where(row => row.GetProperty("source").GetString() is "nativeCalendarDateEdges" or "nativeDateFormatEdges"))
        {
            var validator = new JsonValidator(JsonSerializer.Deserialize<Dictionary<string, string>>(row.GetProperty("rules"))!, options =>
            {
                foreach (var item in row.GetProperty("templates").EnumerateObject()) options.Messages[item.Name] = item.Value.GetString()!;
            });
            Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(message => message.GetString()), validator.Validate(row.GetProperty("input")).All());
            count++;
        }
        Assert.Equal(60, count);
    }

    private sealed class UnreadableDate
    {
        public string Unreadable => throw new InvalidOperationException("Projection must not inspect properties.");
        public override string ToString() => throw new InvalidOperationException("Date rules must not cast objects.");
    }
}
