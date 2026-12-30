using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// Pinned ValidationValidatorTest::testValidateRegex / testValidateNotRegex, using .NET patterns.
public sealed class RegexValidationRuleTests
{
    [Theory]
    [InlineData("\"foo\"", true)]
    [InlineData("\"bar\"", false)]
    [InlineData("12", false)]
    [InlineData("true", false)]
    [InlineData("null", false)]
    [InlineData("[]", false)]
    [InlineData("{}", false)]
    public void ChecksScalarTypeBeforeMatchingOrNegating(string json, bool matches)
    {
        using var value = JsonDocument.Parse(json);
        var supported = value.RootElement.ValueKind is JsonValueKind.String or JsonValueKind.Number;
        Assert.Equal(matches, new RegexValidationRule("foo").Passes(value.RootElement));
        Assert.Equal(supported && !matches, new RegexValidationRule("foo", negate: true).Passes(value.RootElement));
    }

    [Theory]
    [InlineData("foo", true)]
    [InlineData("foobar", true)]
    [InlineData("afoo", false)]
    [InlineData("bar", false)]
    public void MatchesPinnedBeginningOfStringPattern(string value, bool matches)
    {
        Assert.Equal(matches, new RegexValidationRule("^foo").Passes(value));
        Assert.Equal(!matches, new RegexValidationRule("^foo", negate: true).Passes(value));
    }

    [Fact]
    public void AcceptsNumbersAndCallerSuppliedRegexObjects()
    {
        Assert.True(new RegexValidationRule("^123$").Passes(123));
        Assert.True(new RegexValidationRule(@"^12\.5$").Passes(12.5));
        Assert.True(new RegexValidationRule(new Regex("^foo$", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1))).Passes("FOO"));
        Assert.True(new RegexValidationRule("^(foo|bar)$").Passes("bar"));
        Assert.False(new RegexValidationRule(".*", negate: true).Passes(new[] { "foo" }));
        Assert.False(new RegexValidationRule(".*", negate: true).Passes(false));
    }

    [Fact]
    public void PortsPinnedPatternCommaNumberAndWildcardCases()
    {
        var alphabetic = new RegexValidationRule("^[a-z]+$", options: RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        Assert.True(alphabetic.Passes("asdasdf"));
        Assert.False(alphabetic.Passes("aasd234fsd1"));
        Assert.True(new RegexValidationRule("^a,b$").Passes("a,b"));
        Assert.True(new RegexValidationRule("^12$").Passes("12"));
        Assert.True(new RegexValidationRule("^12$").Passes(12));
        Assert.True(new RegexValidationRule("[xyz]", negate: true).Passes("foo bar"));
        Assert.False(new RegexValidationRule("[xyz]", negate: true).Passes("foo xxx bar"));
        Assert.True(new RegexValidationRule("x{3,}", negate: true).Passes("foo bar"));
        using var input = JsonDocument.Parse("{\"x\":{\"y\":{\"z\":\"james\"}}}");
        var validator = new JsonValidator(new Dictionary<string, string> { ["x.*.z"] = "pattern" }, options =>
            options.CustomRules["pattern"] = new RegexValidationRule("^(taylor|james)$", options: RegexOptions.IgnoreCase).ToJsonRule());
        Assert.Equal(0, validator.Validate(input.RootElement).Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UsesCanonicalMessagesAndHonorsPresenceRules(bool negate)
    {
        var name = negate ? "not_regex" : "regex";
        var rule = new RegexValidationRule("^foo$", negate).ToJsonRule();
        using var invalid = JsonDocument.Parse(negate ? "{\"x\":\"foo\"}" : "{\"x\":\"bar\"}");
        var validator = Validator(rule);
        Assert.Equal("The x field format is invalid.", validator.Validate(invalid.RootElement).First("x"));
        var custom = Validator(rule, options => options.Messages["x." + name] = "Invalid format for :attribute.");
        Assert.Equal("Invalid format for x.", custom.Validate(invalid.RootElement).First("x"));
        foreach (var json in new[] { "{}", "{\"x\":\"\"}", "{\"x\":null}" })
        {
            using var input = JsonDocument.Parse(json);
            Assert.Equal(0, validator.Validate(input.RootElement).Count);
        }
    }

    [Fact]
    public void InvalidPatternsFailAtConstructionAndTimeoutFailsBothPolarities()
    {
        Assert.Throws<RegexParseException>(() => new RegexValidationRule("["));
        Assert.Throws<ArgumentNullException>(() => new RegexValidationRule((Regex)null!));
        // Bound an exponential backtracking pattern with a finite timeout.
        var value = new string('a', 100_000) + "!";
        Assert.False(new RegexValidationRule("^(a+)+$", timeout: TimeSpan.FromMilliseconds(1)).Passes(value));
        Assert.False(new RegexValidationRule("^(a+)+$", negate: true, timeout: TimeSpan.FromMilliseconds(1)).Passes(value));
    }

    private static JsonValidator Validator(JsonValidationRule rule, Action<JsonValidationOptions>? configure = null) =>
        new(new Dictionary<string, string> { ["x"] = "nullable|pattern" }, options =>
        {
            options.CustomRules["pattern"] = rule;
            configure?.Invoke(options);
        });
}
