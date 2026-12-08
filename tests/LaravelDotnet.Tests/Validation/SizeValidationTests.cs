using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public class SizeValidationTests
{
    // ValidationValidatorTest::testValidateSize, testValidateMin, testValidateMax and testValidateBetween.
    [Theory]
    [InlineData("\"anc\"", "size:3", true)]
    [InlineData("\"asdad\"", "size:3", false)]
    [InlineData("\"3\"", "min:3", false)]
    [InlineData("\"3\"", "numeric|min:3", true)]
    [InlineData("\"3\"", "size:3|integer", true)]
    [InlineData("\"0.02\"", "numeric|between:0.01,0.02", true)]
    [InlineData("\"0.001\"", "numeric|between:0.01,0.03", false)]
    [InlineData("\"2.001\"", "max:3", false)]
    [InlineData("\"2.001\"", "max:3|numeric", true)]
    [InlineData("[1,2,3]", "array|size:3", true)]
    [InlineData("[1,2,3]", "array|max:2", false)]
    [InlineData("""{"a":0,"b":2}""", "array|between:2,3", true)]
    [InlineData("\"🦀é\"", "size:2", true)]
    [InlineData("\"-0.00100\"", "numeric|between:-2,-0.001", true)]
    [InlineData("\"-0.00101\"", "numeric|min:-0.001", false)]
    [InlineData("\".00001\"", "numeric|size:1e-5", true)]
    [InlineData("\"1000000000000000000000000000001\"", "numeric|min:1000000000000000000000000000002", false)]
    [InlineData("\"1e1001\"", "numeric|min:0", false)]
    public void MeasuresTheAppropriateUnit(string input, string rules, bool expected)
    {
        using var json = JsonDocument.Parse("{\"value\":" + input + "}");
        var validator = new JsonValidator(new Dictionary<string, string> { ["value"] = rules });
        Assert.Equal(expected, validator.Validate(json.RootElement).Count == 0);
    }

    [Fact]
    public void ReportsArrayUnitsAndRejectsMalformedBoundsAtConstruction()
    {
        using var json = JsonDocument.Parse("""{"names":[]}""");
        var validator = new JsonValidator(new Dictionary<string, string> { ["names"] = "array|min:2" });
        Assert.Equal("The names field must have at least 2 items.", validator.Validate(json.RootElement).First());
        Assert.Throws<ArgumentException>(() => new JsonValidator(new Dictionary<string, string> { ["names"] = "between:2" }));
    }
}
