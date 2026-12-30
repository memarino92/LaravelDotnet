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

    private static bool Passes(PasswordValidationRule policy, object value) => Validate(policy.ToJsonRule(), value).Count == 0;
    private static LaravelDotnet.Support.MessageBag Validate(JsonValidationRule rule, object value)
    {
        using var input = JsonDocument.Parse(JsonSerializer.Serialize(new { secret = value }));
        return new JsonValidator(new Dictionary<string, string> { ["secret"] = "policy" }, options => options.CustomRules["policy"] = rule).Validate(input.RootElement);
    }
}
