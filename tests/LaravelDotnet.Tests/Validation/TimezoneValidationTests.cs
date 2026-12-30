using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class TimezoneValidationTests
{
    public static IEnumerable<object[]> LaravelCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "timezone-validation.json")));
        var caseNumber = 0;
        foreach (var row in document.RootElement.EnumerateArray())
            yield return [++caseNumber, row.GetProperty("value").GetRawText(), row.GetProperty("rule").GetString()!, row.GetProperty("valid").GetBoolean()];
    }

    [Theory]
    [MemberData(nameof(LaravelCases))]
    public void MatchesAllPinnedTimezoneCases(int caseNumber, string value, string rule, bool valid)
    {
        using var input = JsonDocument.Parse("{\"foo\":" + value + "}");
        var validator = new JsonValidator(new Dictionary<string, string> { ["foo"] = rule });
        Assert.True(valid == (validator.Validate(input.RootElement).Count == 0), $"Laravel timezone case {caseNumber} ({rule}, {value}) differs.");
    }

    [Theory]
    [InlineData("timezone:unknown")]
    [InlineData("timezone:\"\"")]
    [InlineData("timezone:per_country")]
    [InlineData("timezone:per_country,U")]
    [InlineData("timezone:per_country,USA")]
    public void RejectsInvalidConfigurationAtConstruction(string rule) =>
        Assert.Throws<ArgumentException>(() => new JsonValidator(new Dictionary<string, string> { ["zone"] = rule }));

    [Fact]
    public void HonorsMessagesPresenceAndCountryCase()
    {
        var rules = new Dictionary<string, string> { ["zone"] = "nullable|timezone:per_country,ua", ["missing"] = "timezone" };
        var validator = new JsonValidator(rules, options => options.Messages["zone.timezone"] = "Select a valid zone for :attribute.");
        using var valid = JsonDocument.Parse("{\"zone\":\"Europe/Kyiv\"}");
        Assert.Equal(0, validator.Validate(valid.RootElement).Count);
        Assert.Equal(0, new JsonValidator(new Dictionary<string, string> { ["zone"] = "timezone:" }).Validate(valid.RootElement).Count);
        using var invalid = JsonDocument.Parse("{\"zone\":\"Europe/London\"}");
        Assert.Equal("Select a valid zone for zone.", validator.Validate(invalid.RootElement).First("zone"));
        using var nullable = JsonDocument.Parse("{\"zone\":null}");
        Assert.Equal(0, validator.Validate(nullable.RootElement).Count);
        using var numeric = JsonDocument.Parse("{\"zone\":42}");
        var basic = new JsonValidator(new Dictionary<string, string> { ["zone"] = "timezone" });
        Assert.Equal("The zone field must be a valid timezone.", basic.Validate(numeric.RootElement).First("zone"));
    }

    [Fact]
    public void CompatibilityAndCountryFilteringUsePinnedMetadata()
    {
        using var input = JsonDocument.Parse("{\"zone\":\"GMT\"}");
        Assert.Equal(0, new JsonValidator(new Dictionary<string, string> { ["zone"] = "timezone:all_with_bc" }).Validate(input.RootElement).Count);
        Assert.True(new JsonValidator(new Dictionary<string, string> { ["zone"] = "timezone" }).Validate(input.RootElement).Has("zone"));
        Assert.True(new JsonValidator(new Dictionary<string, string> { ["zone"] = "timezone:per_country,ZZ" }).Validate(input.RootElement).Has("zone"));
    }
}
