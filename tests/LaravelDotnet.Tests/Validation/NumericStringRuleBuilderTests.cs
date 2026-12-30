using System.Globalization;
using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// Pinned ValidationNumericRuleTest and ValidationStringRuleTest.
public sealed class NumericStringRuleBuilderTests
{
    [Fact]
    public void NumericBuildersMatchPinnedDeclarations()
    {
        Assert.Equal("numeric", new NumericValidationRule().ToString());
        Assert.Equal("numeric:strict", new NumericValidationRule(strict: true).ToString());
        Assert.Equal("numeric|between:1,10", new NumericValidationRule().Between(1, 10).ToString());
        Assert.Equal("numeric|between:1.5,10.5", new NumericValidationRule().Between(1.5, 10.5).ToString());
        Assert.Equal("numeric|decimal:2,4", new NumericValidationRule().Decimal(2, 4).ToString());
        Assert.Equal("numeric|decimal:2", new NumericValidationRule().Decimal(2).ToString());
        Assert.Equal("numeric|different:some_field", new NumericValidationRule().Different("some_field").ToString());
        Assert.Equal("numeric|integer|digits:10", new NumericValidationRule().Digits(10).ToString());
        Assert.Equal("numeric|integer|digits_between:2,10", new NumericValidationRule().DigitsBetween(2, 10).ToString());
        Assert.Equal("numeric|gt:some_field|gte:some_field|lt:some_field|lte:some_field", new NumericValidationRule().GreaterThan("some_field")
            .GreaterThanOrEqualTo("some_field").LessThan("some_field").LessThanOrEqualTo("some_field").ToString());
        Assert.Equal("numeric|integer:strict", new NumericValidationRule().Integer(strict: true).ToString());
        Assert.Equal("numeric|max:10.5|min:1.5|max_digits:10|min_digits:2", new NumericValidationRule().Max(10.5).Min(1.5).MaxDigits(10).MinDigits(2).ToString());
        Assert.Equal("numeric|same:some_field", new NumericValidationRule().Same("some_field").ToString());
        Assert.Equal("numeric|integer|size:10", new NumericValidationRule().Exactly(10).ToString());
        Assert.Equal("numeric|integer|multiple_of:10|lte:some_field|max:100", new NumericValidationRule().Integer().MultipleOf(10).LessThanOrEqualTo("some_field").Max(100).ToString());
        Assert.Equal("numeric|decimal:2|same:some_field", new NumericValidationRule().Decimal(2).When(true, rule => rule.Same("some_field"))
            .Unless(true, rule => rule.Different("some_field_2")).ToString());
    }

    [Fact]
    public void StringBuildersMatchPinnedDeclarationsAndRemoveDuplicates()
    {
        Assert.Equal("string", new StringValidationRule().ToString());
        Assert.Equal("string|min:3|max:255|alpha|uppercase", new StringValidationRule().Min(3).Max(255).Alpha().Uppercase().ToString());
        Assert.Equal("string|between:3,255|size:10", new StringValidationRule().Between(3, 255).Exactly(10).ToString());
        Assert.Equal("string|alpha|alpha:ascii|alpha_num|alpha_num:ascii|alpha_dash|alpha_dash:ascii|ascii", new StringValidationRule()
            .Alpha().Alpha(true).AlphaNumeric().AlphaNumeric(true).AlphaDash().AlphaDash(true).Ascii().Alpha().ToString());
        Assert.Equal("string|lowercase|uppercase", new StringValidationRule().Lowercase().Uppercase().ToString());
        Assert.Equal("string|starts_with:foo,bar|ends_with:.com,.org|doesnt_start_with:foo,bar|doesnt_end_with:.exe,.bat", new StringValidationRule()
            .StartsWith("foo", "bar").EndsWith(".com", ".org").DoesntStartWith("foo", "bar").DoesntEndWith(".exe", ".bat").ToString());
        Assert.Equal("string|between:1,100|starts_with:prefix", new StringValidationRule().Between(1, 100)
            .When(true, rule => rule.StartsWith("prefix")).Unless(true, rule => rule.Lowercase()).ToString());
        Assert.Equal("numeric|integer|digits:2", new NumericValidationRule().Integer().Digits(2).Integer().ToString());
    }

    [Theory]
    [InlineData("\"NaN\"", false)]
    [InlineData("\"50\"", true)]
    [InlineData("50", true)]
    [InlineData("5", false)]
    [InlineData("101", false)]
    public void NumericDeclarationsUseExistingRangeValidation(string json, bool passes)
    {
        Assert.Equal(passes, Passes(new NumericValidationRule().Between(10, 100).ToString(), json));
    }

    [Theory]
    [InlineData("\"FOO\"", true)]
    [InlineData("\"FoO\"", false)]
    [InlineData("\"FO\"", false)]
    [InlineData("123", false)]
    public void StringDeclarationsUseExistingSizingAndCasing(string json, bool passes) =>
        Assert.Equal(passes, Passes(new StringValidationRule().Between(3, 10).Uppercase().ToString(), json));

    [Fact]
    public void NumericFormattingIsInvariantAndPreservesDecimalPrecision()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            Assert.Equal("numeric|min:1.25|max:999999999999999999.123|multiple_of:0.1", new NumericValidationRule()
                .Min(1.25).Max(999999999999999999.123m).MultipleOf(0.1m).ToString());
        }
        finally { CultureInfo.CurrentCulture = original; }
    }

    private static bool Passes(string rule, string json)
    {
        using var input = JsonDocument.Parse("{\"value\":" + json + "}");
        return new JsonValidator(new Dictionary<string, string> { ["value"] = "required|" + rule }).Validate(input.RootElement).Count == 0;
    }
}
