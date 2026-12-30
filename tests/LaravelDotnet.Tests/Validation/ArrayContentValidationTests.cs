using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class ArrayContentValidationTests
{
    // First six cases: pinned ValidationValidatorTest::testValidateContains.
    [Theory]
    [InlineData("0", "contains:bar", false)]
    [InlineData("[\"foo\",\"bar\"]", "contains:baz", false)]
    [InlineData("[\"foo\",\"bar\"]", "contains:baz,buzz", false)]
    [InlineData("[\"foo\",\"bar\"]", "contains:foo,buzz", false)]
    [InlineData("[\"foo\",\"bar\"]", "contains:foo", true)]
    [InlineData("[\"foo\",\"bar\"]", "contains:foo,bar", true)]
    [InlineData("{\"first\":\"foo\",\"second\":\"bar\"}", "contains:foo,bar", true)]
    [InlineData("[1]", "contains:01", true)]
    [InlineData("[true]", "contains:anything", true)]
    [InlineData("[false]", "contains:0", true)]
    [InlineData("[null]", "contains:", true)]
    [InlineData("[[\"foo\"]]", "contains:foo", false)]
    [InlineData("[\"foo,bar\"]", "contains:\"foo,bar\"", true)]
    [InlineData("[]", "contains", true)]
    [InlineData("0", "doesnt_contain:bar", false)]
    [InlineData("[\"foo\",\"bar\"]", "doesnt_contain:baz", true)]
    [InlineData("[\"foo\",\"bar\"]", "doesnt_contain:foo,baz", false)]
    [InlineData("{\"name\":\"foo\"}", "doesnt_contain:foo", false)]
    [InlineData("[1]", "doesnt_contain:01", true)]
    [InlineData("[1]", "doesnt_contain:1", false)]
    [InlineData("[true]", "doesnt_contain:anything", true)]
    [InlineData("[true]", "doesnt_contain:1", false)]
    [InlineData("[false]", "doesnt_contain:0", true)]
    [InlineData("[false]", "doesnt_contain:", false)]
    [InlineData("[null]", "doesnt_contain:", false)]
    [InlineData("[[\"foo\"],{\"name\":\"foo\"}]", "doesnt_contain:foo,Array", true)]
    [InlineData("[\"foo,bar\"]", "doesnt_contain:\"foo,bar\"", false)]
    [InlineData("[]", "doesnt_contain:foo", true)]
    [InlineData("{}", "doesnt_contain", true)]
    public void ChecksDirectArrayValuesWithLaravelComparisonRules(string json, string rule, bool expected)
    {
        using var input = JsonDocument.Parse("{\"value\":" + json + "}");
        var errors = new JsonValidator(new Dictionary<string, string> { ["value"] = rule }).Validate(input.RootElement);
        Assert.Equal(expected, errors.Count == 0);
        if (!expected) Assert.True(errors.Has("value"));
    }

    [Fact]
    public void WildcardErrorsAndOptionalFieldsKeepNormalBehavior()
    {
        var validator = new JsonValidator(new Dictionary<string, string>
        {
            ["rows.*.roles"] = "contains:reader,writer",
            ["rows.*.blocked"] = "doesnt_contain:admin,owner",
            ["missing"] = "contains:foo", ["blank"] = "contains:foo", ["nullable"] = "nullable|contains:foo"
        });
        using var input = JsonDocument.Parse("""
            {"rows":[{"roles":["reader"],"blocked":["admin"]},{"roles":["reader","writer"],"blocked":[]}],"blank":"","nullable":null}
            """);
        var errors = validator.Validate(input.RootElement);
        Assert.Equal(2, errors.Count);
        Assert.Equal("The rows.0.roles field is missing a required value.", errors.First("rows.0.roles"));
        Assert.Equal("The rows.0.blocked field must not contain any of the following: admin, owner.", errors.First("rows.0.blocked"));
    }
}
