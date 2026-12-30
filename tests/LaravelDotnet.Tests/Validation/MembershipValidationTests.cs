using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// ValidationValidatorTest::testValidateIn/testValidateNotIn, with current numeric comparison semantics.
public sealed class MembershipValidationTests
{
    [Theory]
    [InlineData("\"foo\"", "In:bar,baz", false)]
    [InlineData("0", "In:bar,baz", false)]
    [InlineData("\"foo\"", "In:foo,baz", true)]
    [InlineData("[\"foo\",\"bar\"]", "Array|In:foo,baz", false)]
    [InlineData("[\"foo\",\"qux\"]", "Array|In:foo,baz,qux", true)]
    [InlineData("[\"foo,bar\",\"qux\"]", "Array|In:\"foo,bar\",baz,qux", true)]
    [InlineData("\"f\\\"o\\\"o\"", "In:\"f\"\"o\"\"o\",baz,qux", true)]
    [InlineData("\"a,b\\nc,d\"", "in:\"a,b\nc,d\"", true)]
    [InlineData("[\"foo\",\"bar\"]", "In:foo,bar", false)]
    [InlineData("[\"foo\",[]]", "Array|In:foo,bar", false)]
    [InlineData("\"foo\"", "NotIn:bar,baz", true)]
    [InlineData("\"foo\"", "NotIn:foo,baz", false)]
    [InlineData("{\"first\":\"foo\",\"second\":\"bar\"}", "array|in:foo,bar", true)]
    [InlineData("[\"foo\",\"blocked\"]", "not_in:blocked", false)]
    [InlineData("[[\"blocked\"]]", "not_in:blocked", true)]
    [InlineData("[]", "array|in:foo", true)]
    [InlineData("{}", "in:foo", false)]
    [InlineData("\"Foo\"", "in:foo", false)]
    [InlineData("\"01\"", "in:1", false)]
    [InlineData("1", "in:01", false)]
    [InlineData("1.0", "in:1", true)]
    [InlineData("true", "in:1", true)]
    [InlineData("false", "in:\"\"", true)]
    [InlineData("null", "in:\"\"", true)]
    [InlineData("null", "in:", false)]
    [InlineData("null", "not_in:", false)]
    [InlineData("[null]", "array|in:", true)]
    [InlineData("1", "not_in:01", false)]
    [InlineData("\"1.0\"", "not_in:1e0", false)]
    [InlineData("\" 1 \"", "not_in:1", false)]
    [InlineData("\"1foo\"", "not_in:1", true)]
    [InlineData("9007199254740992", "not_in:9007199254740993", true)]
    [InlineData("\"foo\"", "in", false)]
    [InlineData("\"foo\"", "not_in", true)]
    public void ChecksAllowedAndForbiddenValues(string json, string rule, bool expected)
    {
        using var value = JsonDocument.Parse(json);
        var input = JsonSerializer.SerializeToElement(new Dictionary<string, JsonElement> { ["name"] = value.RootElement });
        var errors = new JsonValidator(new Dictionary<string, string> { ["name"] = rule }).Validate(input);
        Assert.Equal(expected, errors.Count == 0);
        if (!expected) Assert.Contains("The selected name is invalid.", errors.All());
    }
    [Fact]
    public void WildcardRulesRetainConcreteErrorKeysAndOptionalFieldsSkipMembership()
    {
        using var input = JsonDocument.Parse("{\"items\":[{\"status\":\"open\"},{\"status\":\"closed\"}]}");
        var validator = new JsonValidator(new Dictionary<string, string> { ["items.*.status"] = "in:open,pending", ["missing"] = "in:open" });
        var errors = validator.Validate(input.RootElement); Assert.Equal(new[] { "items.1.status" }, errors.Keys);
        using var nullable = JsonDocument.Parse("{\"status\":null}");
        Assert.Equal(0, new JsonValidator(new Dictionary<string, string> { ["status"] = "nullable|in:open" }).Validate(nullable.RootElement).Count);
    }
}
