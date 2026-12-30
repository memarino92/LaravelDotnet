using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class PasswordAdditionalRulesTests
{
    [Fact]
    public void AdditionalConstraintsReplaceAndSnapshotDeclarationsAndRuleObjects()
    {
        var calls = 0;
        var callback = new JsonValidationRule(context => { calls++; context.Fail("Rejected."); });
        var policy = PasswordValidationRule.Min(2).Rules("ends_with:!", callback).Rules("min:4");
        var snapshot = policy.ToJsonRule();
        policy.Rules(callback);
        Assert.Equal(0, Validate(snapshot, "{\"password\":\"abcd\"}").Count);
        Assert.Equal(0, calls);
        Assert.Equal("Rejected.", Validate(policy.ToJsonRule(), "{\"password\":\"abcd\"}").First("password"));
        Assert.Equal(1, calls);
        policy.Rules();
        Assert.Equal(0, Validate(policy.ToJsonRule(), "{\"password\":\"abcd\"}").Count);
        Assert.Throws<ArgumentNullException>(() => policy.Rules(null!));
        Assert.Throws<ArgumentException>(() => policy.Rules(new object()));
        Assert.Throws<ArgumentException>(() => policy.Rules([null!]));
    }

    [Fact]
    public void AddedRulesUseTheOriginalInputAndConcreteWildcardPath()
    {
        var seen = new List<string>();
        var rule = PasswordValidationRule.Min(2).Letters().Numbers().Rules("same:expected", "tenant").ToJsonRule(options =>
            options.CustomRules["tenant"] = new JsonValidationRule(context =>
            {
                Assert.Equal(42, context.GetValue("tenant").GetInt32());
                seen.Add(context.Attribute);
            }));
        using var input = JsonDocument.Parse("{\"tenant\":42,\"expected\":\"abc1\",\"rows\":[{\"password\":\"abc1\"},{\"password\":\"abc2\"}]}");
        var validator = new JsonValidator(new Dictionary<string, string> { ["rows.*.password"] = "policy" }, options =>
        {
            options.CustomRules["policy"] = rule;
            options.Attributes["rows.*.password"] = "Password :position";
            options.Attributes["expected"] = "approved password";
            options.Messages["same"] = "Wrong :attribute for :other.";
        });
        var errors = validator.Validate(input.RootElement);
        Assert.Equal(new[] { "Wrong Password 2 for approved password." }, errors.All());
        Assert.Equal(new[] { "rows.0.password", "rows.1.password" }, seen);
    }

    [Fact]
    public void BailStillRunsCharacterChecksBeforeApplicationAfterCallbacksAndSkipsBreach()
    {
        var extraCalls = 0;
        var breachCalls = 0;
        var observed = 0;
        var policy = PasswordValidationRule.Min(8).Letters().Numbers().Rules("bail", new JsonValidationRule(_ => extraCalls++))
            .Uncompromised((_, _) => { breachCalls++; return false; });
        var rule = policy.ToJsonRule(options => options.After.Add(context =>
        {
            Assert.Equal(42, context.Input.GetProperty("tenant").GetInt32());
            observed = context.Errors.Count;
        }));
        Assert.Equal(new[]
        {
            "The password field must be at least 8 characters.",
            "The password field must contain at least one letter.",
            "The password field must contain at least one number."
        }, Validate(rule, "{\"password\":\"^^\",\"tenant\":42}").All());
        Assert.Equal(3, observed);
        Assert.Equal(0, extraCalls);
        Assert.Equal(0, breachCalls);
    }

    [Fact]
    public void BlankCharacterChecksRespectNullableAndExplicitPresencePolicies()
    {
        var policy = PasswordValidationRule.Min(2).Letters().ToJsonRule();
        Assert.Equal("The password field must contain at least one letter.", Validate(policy, "{\"password\":\"\"}").First("password"));
        Assert.Equal(0, Validate(policy, "{\"password\":\"\"}", "nullable|policy").Count);
        Assert.Equal(0, Validate(policy, "{}").Count);
        var explicitPolicy = PasswordValidationRule.Min(2).Letters();
        Assert.Same(explicitPolicy, PasswordValidationRule.Required(explicitPolicy));
        Assert.Equal("The password field is required.", Validate(explicitPolicy.ToJsonRule(), "{}").First("password"));
        Assert.Throws<ArgumentNullException>(() => PasswordValidationRule.Required(null!));
        Assert.Throws<ArgumentNullException>(() => PasswordValidationRule.Sometimes(null!));
    }

    [Fact]
    public void MessagesRetainTheirConstraintKeysAndLiteralInputPlaceholders()
    {
        using var input = JsonDocument.Parse("{\"password\":\"abc:attribute\"}");
        var validator = new JsonValidator(new Dictionary<string, string> { ["password"] = "policy" }, options =>
        {
            options.CustomRules["policy"] = PasswordValidationRule.Min(50).ToJsonRule();
            options.Attributes["password"] = "secret";
            options.Messages["min"] = "Invalid :input for :attribute.";
        });
        Assert.Equal("Invalid abc:attribute for secret.", validator.Validate(input.RootElement).First("password"));
    }

    private static LaravelDotnet.Support.MessageBag Validate(JsonValidationRule rule, string json, string declaration = "policy")
    {
        using var input = JsonDocument.Parse(json);
        return new JsonValidator(new Dictionary<string, string> { ["password"] = declaration }, options => options.CustomRules["policy"] = rule).Validate(input.RootElement);
    }
}
