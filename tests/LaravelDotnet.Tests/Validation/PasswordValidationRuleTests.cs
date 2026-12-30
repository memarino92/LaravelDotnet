using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

// Pinned ValidationPasswordRuleTest local policy cases.
public sealed class PasswordValidationRuleTests
{
    [Theory]
    [InlineData("a", false)]
    [InlineData("ff", false)]
    [InlineData("12", false)]
    [InlineData("333", true)]
    [InlineData("abcd", true)]
    [InlineData("接2133手田", true)]
    public void MinimumCountsUnicodeCharacters(string value, bool passes) => Assert.Equal(passes, Passes(PasswordValidationRule.Min(3), value));

    [Theory]
    [InlineData("mixed", "nn", false)]
    [InlineData("mixed", "MM", false)]
    [InlineData("mixed", "Nn", true)]
    [InlineData("mixed", "Mn", true)]
    [InlineData("mixed", "âA", true)]
    [InlineData("mixed", "a\nA", false)]
    [InlineData("mixed", "a\nAa", true)]
    [InlineData("letters", "11", false)]
    [InlineData("letters", "^^", false)]
    [InlineData("letters", "**", false)]
    [InlineData("letters", "1a", true)]
    [InlineData("letters", "â1", true)]
    [InlineData("letters", "1 京都府", true)]
    [InlineData("letters", "𐐀1", true)]
    [InlineData("numbers", "aa", false)]
    [InlineData("numbers", "  a", false)]
    [InlineData("numbers", "京都府", false)]
    [InlineData("numbers", "1a", true)]
    [InlineData("numbers", "00", true)]
    [InlineData("numbers", "京都府 1", true)]
    [InlineData("numbers", "aⅧ", true)]
    [InlineData("symbols", "ab", false)]
    [InlineData("symbols", "1v", false)]
    [InlineData("symbols", "n^d", true)]
    [InlineData("symbols", "d^!", true)]
    [InlineData("symbols", "âè$", true)]
    [InlineData("symbols", "金廿土弓竹中；", true)]
    [InlineData("symbols", "a ", true)]
    [InlineData("symbols", "a\t", false)]
    [InlineData("symbols", "a😀", true)]
    public void CharacterRequirementsFollowUnicodeCategories(string requirement, string value, bool passes)
    {
        var policy = PasswordValidationRule.Min(2);
        _ = requirement switch { "mixed" => policy.MixedCase(), "letters" => policy.Letters(), "numbers" => policy.Numbers(), _ => policy.Symbols() };
        Assert.Equal(passes, Passes(policy, value));
    }

    [Fact]
    public void MaximumConditionalsAndSnapshotsCompose()
    {
        var policy = PasswordValidationRule.Min(2).Max(4).When(true, rule => rule.Symbols()).Unless(true, rule => rule.Numbers());
        Assert.True(Passes(policy, "ab!"));
        Assert.False(Passes(policy, "abcde!"));
        Assert.False(Passes(policy, "abcd"));
        var compiled = policy.ToJsonRule();
        policy.Numbers();
        Assert.Equal(0, Validate(compiled, "ab!").Count);
        Assert.False(Passes(policy, "ab!"));
        Assert.True(Passes(new PasswordValidationRule(0), "a"));
    }

    [Fact]
    public void ReportsBaseAndCategoryFailuresInSourceOrderAndFormatsOuterAttribute()
    {
        var policy = PasswordValidationRule.Min(8).MixedCase().Letters().Symbols().Numbers();
        var errors = Validate(policy.ToJsonRule(), "123");
        Assert.Equal(new[]
        {
            "The secret field must be at least 8 characters.",
            "The secret field must contain at least one uppercase and one lowercase letter.",
            "The secret field must contain at least one letter.",
            "The secret field must contain at least one symbol."
        }, errors.All());
        Assert.Equal(new[] { "The secret field must be a string." }, Validate(policy.ToJsonRule(), 123456789).All());
    }

    [Fact]
    public void CategoryMessagesCanBeConfiguredAndMissingBlankNullableSkip()
    {
        var rule = PasswordValidationRule.Min(2).Symbols().ToJsonRule(options => options.Messages["password.symbols"] = "Add a symbol to :attribute.");
        Assert.Equal("Add a symbol to secret.", Validate(rule, "ab").First("secret"));
        var validator = new JsonValidator(new Dictionary<string, string> { ["secret"] = "nullable|policy" }, options => options.CustomRules["policy"] = rule);
        foreach (var json in new[] { "{}", "{\"secret\":null}", "{\"secret\":\"\"}" })
        {
            using var input = JsonDocument.Parse(json);
            Assert.Equal(0, validator.Validate(input.RootElement).Count);
        }
    }

    // ValidationPasswordRuleTest::testUncompromised, with its deterministic breach counts.
    [Theory]
    [InlineData("123456", 25_000_000, 0, false)]
    [InlineData("password", 10_000_000, 0, false)]
    [InlineData("welcome", 500_000, 0, false)]
    [InlineData("abc123", 300_000, 0, false)]
    [InlineData("123456789", 20_000_000, 0, false)]
    [InlineData("12345678", 15_000_000, 0, false)]
    [InlineData("nuno", 5_000_000, 0, false)]
    [InlineData("nuno", 5_000_000, 9_999_999, true)]
    [InlineData("手田日尸Ｚ難金木水口火女月土廿卜竹弓一十山", 0, 0, true)]
    [InlineData("!p8VrB", 0, 0, true)]
    [InlineData("&xe6VeKWF#n4", 0, 0, true)]
    [InlineData("%HurHUnw7zM!", 0, 0, true)]
    [InlineData("rundeliekend", 0, 0, true)]
    [InlineData("7Z^k5EvqQ9g%c!Jt9$ufnNpQy#Kf", 0, 0, true)]
    [InlineData("NRs*Gz2@hSmB$vVBSPDfqbRtEzk4nF7ZAbM29VMW$BPD%b2U%3VmJAcrY5eZGVxP%z%apnwSX", 0, 0, true)]
    [InlineData("boundary", 5, 5, true)]
    [InlineData("boundary", 6, 5, false)]
    public void CompromiseVerifierReceivesOriginalValueAndThreshold(string password, int count, int threshold, bool passes)
    {
        var calls = 0;
        var policy = PasswordValidationRule.Min(2).Uncompromised((value, limit) =>
        {
            calls++;
            Assert.Equal(password, value);
            Assert.Equal(threshold, limit);
            return count <= limit;
        }, threshold);
        Assert.Equal(passes, Passes(policy, password));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void LocalFailuresAndAfterCallbacksSkipCompromiseChecks()
    {
        var calls = 0;
        var policy = PasswordValidationRule.Min(8).MixedCase().Numbers().Uncompromised((_, _) => { calls++; return false; });
        Assert.False(Passes(policy, "short"));
        Assert.False(Passes(policy, 123456789));
        Assert.Equal(0, calls);
        var rule = policy.ToJsonRule(options => options.After.Add(context => context.Errors.Add("password", "Application rejection.")));
        Assert.Equal("Application rejection.", Validate(rule, "Password123").First("secret"));
        Assert.Equal(0, calls);
        Assert.False(Passes(policy, "Password123"));
        Assert.Equal(1, calls);
    }

    [Fact]
    public void CompromisePoliciesSnapshotAndFormatTheirCanonicalMessage()
    {
        var policy = PasswordValidationRule.Min(2).Uncompromised((_, limit) => limit >= 5, 1);
        var original = policy.ToJsonRule();
        var customized = policy.ToJsonRule(options => options.Messages["password.uncompromised"] = "Choose a safer :attribute.");
        policy.Uncompromised((_, _) => true, 10);
        Assert.Equal("The given secret has appeared in a data leak. Please choose a different secret.", Validate(original, "password").First("secret"));
        Assert.Equal("Choose a safer secret.", Validate(customized, "password").First("secret"));
        Assert.True(Passes(policy, "password"));
        Assert.Throws<ArgumentNullException>(() => policy.Uncompromised(null!));
        var throwing = PasswordValidationRule.Min(2).Uncompromised((_, _) => throw new InvalidOperationException("Unavailable verifier."));
        Assert.Throws<InvalidOperationException>(() => Passes(throwing, "password"));
    }

    // ValidationPasswordRuleTest::testToPasswordRulesString.
    [Fact]
    public void BrowserGenerationHintsMatchPinnedLaravelStrings()
    {
        Assert.Equal("minlength: 8;", PasswordValidationRule.Min(8).ToPasswordRulesString());
        Assert.Equal("minlength: 8; maxlength: 64;", PasswordValidationRule.Min(8).Max(64).ToPasswordRulesString());
        Assert.Equal("minlength: 8; required: lower; required: upper;", PasswordValidationRule.Min(8).MixedCase().ToPasswordRulesString());
        Assert.Equal("minlength: 8; required: lower;", PasswordValidationRule.Min(8).Letters().ToPasswordRulesString());
        Assert.Equal("minlength: 8; required: digit;", PasswordValidationRule.Min(8).Numbers().ToPasswordRulesString());
        Assert.Equal("minlength: 8; required: special;", PasswordValidationRule.Min(8).Symbols().ToPasswordRulesString());
        Assert.Equal("minlength: 12; maxlength: 64; required: lower; required: upper; required: digit; required: special;",
            PasswordValidationRule.Min(12).Max(64).MixedCase().Numbers().Symbols().ToPasswordRulesString());
    }

    [Fact]
    public void GenerationHintsUseCurrentPolicyInvariantNumbersAndDoNotQueryVerifier()
    {
        var original = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("ar-SA");
            var policy = PasswordValidationRule.Min(0).Max(0).MixedCase().Letters().Uncompromised((_, _) => throw new InvalidOperationException());
            var hints = policy.ToPasswordRulesString();
            Assert.Equal("minlength: 1; required: lower; required: upper;", hints);
            policy.Max(24).Symbols().Numbers();
            Assert.Equal("minlength: 1; maxlength: 24; required: lower; required: upper; required: digit; required: special;", policy.ToPasswordRulesString());
            Assert.Equal("minlength: 1; required: lower; required: upper;", hints);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = original; }
    }

    private static bool Passes(PasswordValidationRule policy, object value) => Validate(policy.ToJsonRule(), value).Count == 0;
    private static LaravelDotnet.Support.MessageBag Validate(JsonValidationRule rule, object value)
    {
        using var input = JsonDocument.Parse(JsonSerializer.Serialize(new { secret = value }));
        return new JsonValidator(new Dictionary<string, string> { ["secret"] = "policy" }, options => options.CustomRules["policy"] = rule).Validate(input.RootElement);
    }
}
