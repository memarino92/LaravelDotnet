using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// Pinned ValidationRequiredIfTest, ValidationProhibitedIfTest and ValidationExcludeIfTest.
public sealed class ConditionalRuleBuilderTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SerializesBooleanAndCallbackConditions(bool enabled)
    {
        Assert.Equal(enabled ? "required" : "", new RequiredIfRule(enabled).ToString());
        Assert.Equal(enabled ? "required" : "", new RequiredIfRule(() => enabled).ToString());
        Assert.Equal(enabled ? "prohibited" : "", new ProhibitedIfRule(enabled).ToString());
        Assert.Equal(enabled ? "prohibited" : "", new ProhibitedIfRule(() => enabled).ToString());
        Assert.Equal(enabled ? "exclude" : "", new ExcludeIfRule(enabled).ToString());
        Assert.Equal(enabled ? "exclude" : "", new ExcludeIfRule(() => enabled).ToString());
    }

    [Fact]
    public void RequiredNullableConditionIsFalseAndNullCallbacksAreRejected()
    {
        Assert.Equal("", new RequiredIfRule((bool?)null).ToString());
        Assert.Throws<ArgumentNullException>(() => new RequiredIfRule((Func<bool>)null!));
        Assert.Throws<ArgumentNullException>(() => new ProhibitedIfRule((Func<bool>)null!));
        Assert.Throws<ArgumentNullException>(() => new ExcludeIfRule((Func<bool>)null!));
    }

    [Fact]
    public void EvaluatesCallbackOnEachConversionAndPropagatesExceptions()
    {
        var enabled = false;
        var calls = 0;
        var rule = new RequiredIfRule(() => { calls++; return enabled; });
        Assert.Equal(0, calls);
        Assert.Equal("", rule.ToString());
        enabled = true;
        Assert.Equal("required", rule.ToString());
        Assert.Equal(2, calls);
        var exception = new InvalidOperationException("condition failed");
        Assert.Same(exception, Assert.Throws<InvalidOperationException>(() => new ExcludeIfRule(() => throw exception).ToString()));
    }

    [Theory]
    [InlineData("{}", true)]
    [InlineData("{\"x\":\"\"}", true)]
    [InlineData("{\"x\":\"foo\"}", false)]
    public void RequiredDeclarationValidatesPresence(string json, bool fails)
    {
        using var input = JsonDocument.Parse(json);
        Assert.Equal(fails, Validator(new RequiredIfRule(true).ToString()).Validate(input.RootElement).Has("x"));
        Assert.False(Validator(new RequiredIfRule(false).ToString()).Validate(input.RootElement).Has("x"));
    }

    [Theory]
    [InlineData("{}", false)]
    [InlineData("{\"x\":\"\"}", false)]
    [InlineData("{\"x\":\"foo\"}", true)]
    public void ProhibitedDeclarationRejectsNonemptyValues(string json, bool fails)
    {
        using var input = JsonDocument.Parse(json);
        Assert.Equal(fails, Validator(new ProhibitedIfRule(true).ToString()).Validate(input.RootElement).Has("x"));
        Assert.False(Validator(new ProhibitedIfRule(false).ToString()).Validate(input.RootElement).Has("x"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExcludedValuesAreRemovedFromValidatedOutput(bool enabled)
    {
        using var input = JsonDocument.Parse("{\"x\":\"FOO\",\"bar\":\"BAR\"}");
        var validator = new JsonValidator(new Dictionary<string, string>
        {
            ["x"] = new ExcludeIfRule(() => enabled).ToString(), ["bar"] = "nullable"
        });
        var data = validator.Validated(input.RootElement);
        Assert.Equal(!enabled, data.ContainsKey("x"));
        Assert.Equal("BAR", data["bar"]);
    }

    private static JsonValidator Validator(string rule) => new(new Dictionary<string, string> { ["x"] = "string|" + rule });
}
