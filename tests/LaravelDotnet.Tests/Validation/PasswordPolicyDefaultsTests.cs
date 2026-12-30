using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

[CollectionDefinition("Password defaults", DisableParallelization = true)]
public sealed class PasswordDefaultsCollection;

// ValidationPasswordRuleTest::testDefaultRules, testRequired, testSometimes,
// testRequiredWithMissingValue and testNullableWithEmptyString.
[Collection("Password defaults")]
public sealed class PasswordPolicyDefaultsTests : IDisposable
{
    public PasswordPolicyDefaultsTests() => PasswordValidationRule.ResetDefaults();
    public void Dispose() => PasswordValidationRule.ResetDefaults();

    [Fact]
    public void UnconfiguredAndNullFactoryDefaultsAreFreshEightCharacterPolicies()
    {
        var first = PasswordValidationRule.Default();
        Assert.NotSame(first, PasswordValidationRule.Defaults());
        Assert.Equal("minlength: 8;", first.ToPasswordRulesString());
        PasswordValidationRule.Defaults(() => null);
        Assert.Equal("minlength: 8;", PasswordValidationRule.Default().ToPasswordRulesString());
        Assert.NotSame(PasswordValidationRule.Default(), PasswordValidationRule.Default());
        Assert.Throws<ArgumentNullException>(() => PasswordValidationRule.Defaults((PasswordValidationRule)null!));
        Assert.Throws<ArgumentNullException>(() => PasswordValidationRule.Defaults((Func<PasswordValidationRule?>)null!));
    }

    [Fact]
    public void DefaultsAcceptInstancesAndFactoriesAndExplicitMinRemainsIndependent()
    {
        var shared = PasswordValidationRule.Min(6).Letters();
        PasswordValidationRule.Defaults(shared);
        Assert.Same(shared, PasswordValidationRule.Defaults());
        Assert.Equal(0, Validate(PasswordValidationRule.Required().ToJsonRule(), "{\"password\":\"Password123\"}").Count);
        var calls = 0;
        PasswordValidationRule.Defaults(() => { calls++; return PasswordValidationRule.Min(12).Symbols(); });
        Assert.NotSame(PasswordValidationRule.Default(), PasswordValidationRule.Default());
        Assert.Equal(2, calls);
        Assert.Equal("minlength: 2;", PasswordValidationRule.Min(2).ToPasswordRulesString());
        PasswordValidationRule.ResetDefaults();
        Assert.Equal("minlength: 8;", PasswordValidationRule.Default().ToPasswordRulesString());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"password\":null}")]
    [InlineData("{\"password\":\"\"}")]
    public void RequiredFactoryRejectsMissingAndEmptyEvenWithNullable(string json)
    {
        var rule = PasswordValidationRule.Required().ToJsonRule();
        Assert.Equal("The password field is required.", Validate(rule, json, nullable: true).First("password"));
    }

    [Theory]
    [InlineData("short", false)]
    [InlineData("12345678", true)]
    [InlineData("password123", true)]
    public void PresenceFactoriesRetainMinimumAndComposedPolicy(string password, bool valid)
    {
        var json = JsonSerializer.Serialize(new { password });
        Assert.Equal(valid, Validate(PasswordValidationRule.Required().ToJsonRule(), json).Count == 0);
        Assert.Equal(valid, Validate(PasswordValidationRule.Sometimes().ToJsonRule(), json).Count == 0);
        Assert.Equal(0, Validate(PasswordValidationRule.Required().MixedCase().Numbers().ToJsonRule(), "{\"password\":\"Password1\"}").Count);
    }

    [Fact]
    public void SometimesSkipsMissingAndNullableValuesAndCompiledPresenceSnapshots()
    {
        var optional = PasswordValidationRule.Sometimes().Letters().Numbers().ToJsonRule();
        foreach (var json in new[] { "{}", "{\"password\":null}", "{\"password\":\"\"}" }) Assert.Equal(0, Validate(optional, json, nullable: true).Count);
        var shared = PasswordValidationRule.Min(8);
        PasswordValidationRule.Defaults(shared);
        var before = shared.ToJsonRule();
        var after = PasswordValidationRule.Required().ToJsonRule();
        Assert.Equal(0, Validate(before, "{}").Count);
        Assert.Equal(1, Validate(after, "{}").Count);
    }

    private static LaravelDotnet.Support.MessageBag Validate(JsonValidationRule rule, string json, bool nullable = false)
    {
        using var input = JsonDocument.Parse(json);
        return new JsonValidator(new Dictionary<string, string> { ["password"] = (nullable ? "nullable|" : "") + "policy" }, options => options.CustomRules["policy"] = rule).Validate(input.RootElement);
    }
}
