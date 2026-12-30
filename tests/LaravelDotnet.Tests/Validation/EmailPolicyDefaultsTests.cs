using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

[CollectionDefinition("Email defaults", DisableParallelization = true)]
public sealed class EmailDefaultsCollection;

[Collection("Email defaults")]
public sealed class EmailPolicyDefaultsTests : IDisposable
{
    public EmailPolicyDefaultsTests() => EmailValidationRule.ResetDefaults();
    public void Dispose() => EmailValidationRule.ResetDefaults();

    // ValidationEmailRuleTest::testItCanSetDefaultUsing.
    [Fact]
    public void DefaultFactoriesChangeThePolicyUsingPinnedSpoofingExamples()
    {
        const string mixed = "admin@examрle.com";
        Assert.True(EmailValidationRule.Default().Passes(mixed));
        EmailValidationRule.Defaults(() => new EmailValidationRule().PreventSpoofing());
        Assert.False(EmailValidationRule.Default().Passes(mixed));
        EmailValidationRule.Defaults(() => new EmailValidationRule().RfcCompliant());
        Assert.True(EmailValidationRule.Default().Passes(mixed));
        EmailValidationRule.Defaults(() => new EmailValidationRule().PreventSpoofing());
        Assert.False(EmailValidationRule.Default().Passes(mixed));
        Assert.True(new EmailValidationRule().Passes(mixed));
        using var input = JsonDocument.Parse(JsonSerializer.Serialize(new { x = mixed }));
        Assert.Equal(0, new JsonValidator(new Dictionary<string, string> { ["x"] = "email" }).Validate(input.RootElement).Count);
    }

    [Fact]
    public void InstanceIdentityAndCompiledSnapshotsSurviveRegistrationChanges()
    {
        var shared = new EmailValidationRule().Strict();
        EmailValidationRule.Defaults(shared);
        Assert.Same(shared, EmailValidationRule.Defaults());
        var compiled = EmailValidationRule.Default().ToJsonRule();
        EmailValidationRule.Defaults(() => new EmailValidationRule().RfcCompliant());
        Assert.True(EmailValidationRule.Default().Passes("user@localhost"));
        using var input = JsonDocument.Parse("{\"x\":\"user@localhost\"}");
        var validator = new JsonValidator(new Dictionary<string, string> { ["x"] = "policy" }, options => options.CustomRules["policy"] = compiled);
        Assert.Equal(1, validator.Validate(input.RootElement).Count);
    }

    [Fact]
    public void EmptyDefaultsAndNullFactoriesCreateFreshPoliciesAndResetClearsTheRegistration()
    {
        Assert.NotSame(EmailValidationRule.Default(), EmailValidationRule.Default());
        Assert.Equal("email", EmailValidationRule.Defaults().ToString());
        EmailValidationRule.Defaults(() => null);
        Assert.NotSame(EmailValidationRule.Default(), EmailValidationRule.Default());
        Assert.Equal("email", EmailValidationRule.Default().ToString());
        var calls = 0;
        EmailValidationRule.Defaults(() => { calls++; return new EmailValidationRule().Strict(); });
        Assert.NotSame(EmailValidationRule.Default(), EmailValidationRule.Default());
        Assert.Equal(2, calls);
        EmailValidationRule.ResetDefaults();
        Assert.Equal("email", EmailValidationRule.Default().ToString());
        Assert.Throws<ArgumentNullException>(() => EmailValidationRule.Defaults((EmailValidationRule)null!));
        Assert.Throws<ArgumentNullException>(() => EmailValidationRule.Defaults((Func<EmailValidationRule?>)null!));
    }
}
