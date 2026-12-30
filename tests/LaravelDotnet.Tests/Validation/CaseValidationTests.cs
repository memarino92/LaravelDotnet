using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// ValidationValidatorTest::testLowercase/testUppercase plus full Unicode casing edges.
public sealed class CaseValidationTests
{
    [Theory]
    [InlineData("lowercase", true, false)]
    [InlineData("MixedCase", false, false)]
    [InlineData("UPPERCASE", false, true)]
    [InlineData("carácter multibyte", true, false)]
    [InlineData("carÁcter multibyte", false, false)]
    [InlineData("CARÁCTER MULTIBYTE", false, true)]
    [InlineData("123_-😀", true, true)]
    [InlineData("عربي", true, true)]
    [InlineData("ß", true, false)]
    [InlineData("ẞ", false, true)]
    [InlineData("ﬃ", true, false)]
    [InlineData("İ", false, true)]
    [InlineData("i\u0307", true, false)]
    [InlineData("\u1F88", false, false)]
    [InlineData("𐐀", false, true)]
    [InlineData("𐐨", true, false)]
    [InlineData("𝐀", true, true)]
    public void ChecksWhetherUnicodeCaseMappingLeavesTextUnchanged(string value, bool lower, bool upper)
    {
        var input = JsonSerializer.SerializeToElement(new { value });
        foreach (var (rule, expected) in new[] { ("lowercase", lower), ("uppercase", upper) })
        {
            var errors = new JsonValidator(new Dictionary<string, string> { ["value"] = rule }).Validate(input);
            Assert.Equal(expected, errors.Count == 0);
            if (!expected) Assert.Equal($"The value field must be {rule}.", errors.First());
        }
    }
    [Theory]
    [InlineData("12")]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    public void NonStringsAreRejectedUnlessNullable(string json)
    {
        using var document = JsonDocument.Parse("{\"value\":" + json + "}");
        foreach (var rule in new[] { "lowercase", "uppercase" })
            Assert.NotEmpty(new JsonValidator(new Dictionary<string, string> { ["value"] = rule }).Validate(document.RootElement).All());
    }
    [Fact]
    public void MissingBlankAndNullableValuesFollowExistingRuleBehavior()
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["missing"] = "uppercase", ["blank"] = "lowercase", ["nullable"] = "nullable|uppercase" });
        using var input = JsonDocument.Parse("{\"blank\":\"\",\"nullable\":null}");
        Assert.Equal(0, validator.Validate(input.RootElement).Count);
    }
    [Fact]
    public void CultureDoesNotChangeCaseValidationAndWildcardsKeepErrorPaths()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
            using var input = JsonDocument.Parse("{\"items\":[\"i\",\"I\",\"İ\"]}");
            var errors = new JsonValidator(new Dictionary<string, string> { ["items.*"] = "lowercase" }).Validate(input.RootElement);
            Assert.Equal(new[] { "items.1", "items.2" }, errors.Keys);
        }
        finally { CultureInfo.CurrentCulture = previous; }
    }
}
