using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// Pinned ValidationValidatorTest::multipleOfDataProvider.
public sealed class MultipleOfValidationTests
{
    [Theory]
    [InlineData("0", "0", false)]
    [InlineData("0", "10", true)]
    [InlineData("10", "0", false)]
    [InlineData("0", "10.1", true)]
    [InlineData("10.1", "0", false)]
    [InlineData("0", "-10", true)]
    [InlineData("-10", "0", false)]
    [InlineData("0", "-10.1", true)]
    [InlineData("-10.1", "0", false)]
    [InlineData("10", "10", true)]
    [InlineData("10", "5", true)]
    [InlineData("10", "4", false)]
    [InlineData("20", "10", true)]
    [InlineData("5", "10", false)]
    [InlineData("10", "-5", true)]
    [InlineData("10", "-4", false)]
    [InlineData("-20", "10", true)]
    [InlineData("-5", "10", false)]
    [InlineData("-10", "-10", true)]
    [InlineData("-10", "-5", true)]
    [InlineData("-10", "-4", false)]
    [InlineData("-20", "-10", true)]
    [InlineData("-5", "-10", false)]
    [InlineData("10", "10.0", true)]
    [InlineData("10", "5.0", true)]
    [InlineData("10", "4.0", false)]
    [InlineData("20.0", "10", true)]
    [InlineData("5.0", "10", false)]
    [InlineData("10.0", "-10.0", true)]
    [InlineData("10", "-5.0", true)]
    [InlineData("10", "-4.0", false)]
    [InlineData("-20.0", "10", true)]
    [InlineData("-5.0", "10", false)]
    [InlineData("-10", "5.0", true)]
    [InlineData("-10", "4.0", false)]
    [InlineData("20.0", "-10", true)]
    [InlineData("5.0", "-10", false)]
    [InlineData("10.5", "10.5", true)]
    [InlineData("10.5", "0.5", true)]
    [InlineData("10.5", "0.3", true)]
    [InlineData("31.5", "10.5", true)]
    [InlineData("31.6", "10.5", false)]
    [InlineData("10.5", "-0.5", true)]
    [InlineData("10.5", "-0.3", true)]
    [InlineData("-31.5", "10.5", true)]
    [InlineData("-31.6", "10.5", false)]
    [InlineData("-10.5", "-10.5", true)]
    [InlineData("-10.5", "-0.5", true)]
    [InlineData("-10.5", "-0.3", true)]
    [InlineData("-31.5", "-10.5", true)]
    [InlineData("-31.6", "-10.5", false)]
    [InlineData("2", "0.1", true)]
    [InlineData("0.75", "0.05", true)]
    [InlineData("0.9", "0.3", true)]
    [InlineData("\"foo\"", "1", false)]
    [InlineData("1", "foo", false)]
    [InlineData("\"foo\"", "foo", false)]
    [InlineData("1", "", false)]
    [InlineData("\" 10.5 \"", " 0.3 ", true)]
    [InlineData("\"9007199254740993\"", "3", true)]
    [InlineData("\"9007199254740993\"", "2", false)]
    [InlineData("\"1e-100000000\"", "2", false)]
    [InlineData("\"1\"", "1e-100000000", true)]
    [InlineData("\"1\"", "3e-100000000", false)]
    [InlineData("\"1\"", "1e100000000", false)]
    [InlineData("true", "1", false)]
    [InlineData("[]", "1", false)]
    [InlineData("{}", "1", false)]
    public void MatchesExactDecimalMultiples(string json, string divisor, bool expected)
    {
        using var input = JsonDocument.Parse("{\"value\":" + json + "}");
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = "multiple_of:" + divisor });
        var errors = validator.Validate(input.RootElement);
        Assert.Equal(expected, errors.Count == 0);
        if (!expected) Assert.Equal($"The value field must be a multiple of {divisor.TrimEnd()}.", errors.First());
    }

    [Fact]
    public void MissingBlankAndNullableValuesKeepNormalRuleBehavior()
    {
        using var input = JsonDocument.Parse("{\"blank\":\"\",\"nullable\":null}");
        var validator = new JsonValidator(new Dictionary<string, string>
        {
            ["missing"] = "multiple_of:2", ["blank"] = "multiple_of:2", ["nullable"] = "nullable|multiple_of:2"
        });
        Assert.Equal(0, validator.Validate(input.RootElement).Count);
        Assert.Throws<ArgumentException>(() => new JsonValidator(new Dictionary<string, string> { ["value"] = "multiple_of" }));
    }
}
