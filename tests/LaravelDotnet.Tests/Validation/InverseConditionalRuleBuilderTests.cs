using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// Pinned ValidationRequiredUnlessRuleTest, ValidationProhibitedUnlessRuleTest, ValidationExcludeUnlessRuleTest.
public sealed class InverseConditionalRuleBuilderTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FormatsBooleanAndCallableInverseConditions(bool condition)
    {
        Assert.Equal(condition ? "" : "required", new RequiredUnlessRule(condition).ToString());
        Assert.Equal(condition ? "" : "required", new RequiredUnlessRule(() => condition).ToString());
        Assert.Equal(condition ? "" : "prohibited", new ProhibitedUnlessRule(condition).ToString());
        Assert.Equal(condition ? "" : "prohibited", new ProhibitedUnlessRule(() => condition).ToString());
        Assert.Equal(condition ? "" : "exclude", new ExcludeUnlessRule(condition).ToString());
        Assert.Equal(condition ? "" : "exclude", new ExcludeUnlessRule(() => condition).ToString());
    }

    [Fact]
    public void NullRequiredConditionIsFalseWhileNullCallbacksAreRejected()
    {
        Assert.Equal("required", new RequiredUnlessRule((bool?)null).ToString());
        Assert.Throws<ArgumentNullException>(() => new RequiredUnlessRule((Func<bool>)null!));
        Assert.Throws<ArgumentNullException>(() => new ProhibitedUnlessRule((Func<bool>)null!));
        Assert.Throws<ArgumentNullException>(() => new ExcludeUnlessRule((Func<bool>)null!));
    }

    [Fact]
    public void ReevaluatesCallbackEachTime()
    {
        var condition = true;
        var calls = 0;
        var rule = new ExcludeUnlessRule(() => { calls++; return condition; });
        Assert.Equal(0, calls);
        Assert.Equal("", rule.ToString());
        condition = false;
        Assert.Equal("exclude", rule.ToString());
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GeneratedRulesControlPresenceProhibitionAndExtraction(bool condition)
    {
        using var missing = JsonDocument.Parse("{}");
        using var input = JsonDocument.Parse("{\"foo\":\"FOO\",\"bar\":\"BAR\"}");
        JsonValidator Validator(string rule) => new(new Dictionary<string, string> { ["foo"] = rule, ["bar"] = "nullable" });
        Assert.Equal(!condition, Validator(new RequiredUnlessRule(condition).ToString()).Validate(missing.RootElement).Has("foo"));
        Assert.Equal(!condition, Validator(new ProhibitedUnlessRule(condition).ToString()).Validate(input.RootElement).Has("foo"));
        var data = Validator(new ExcludeUnlessRule(condition).ToString()).Validated(input.RootElement);
        Assert.Equal(condition, data.ContainsKey("foo"));
        Assert.Equal("BAR", data["bar"]);
    }
}
