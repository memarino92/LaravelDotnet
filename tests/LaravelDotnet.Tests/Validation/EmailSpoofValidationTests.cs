using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class EmailSpoofValidationTests
{
    public static IEnumerable<object[]> LaravelCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "email-spoof-validation.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(LaravelCases))]
    public void MatchesPinnedIcuScriptAndCombinationMatrix(int number, string json)
    {
        using var document = JsonDocument.Parse(json);
        var row = document.RootElement;
        var input = row.GetProperty("input");
        var rule = row.GetProperty("rules").GetProperty("x").GetString()!;
        var valid = row.GetProperty("valid").GetBoolean();
        var validator = new JsonValidator(new Dictionary<string, string> { ["x"] = rule });
        Assert.True(valid == (validator.Validate(input).Count == 0), $"Spoof reference case {number} ({row.GetProperty("source")}): {input}");
        var policy = new EmailValidationRule().PreventSpoofing();
        if (rule.Contains("rfc", StringComparison.Ordinal)) policy.RfcCompliant();
        if (rule.Contains("strict", StringComparison.Ordinal)) policy.Strict();
        Assert.Equal(rule, policy.ToString());
        var fluent = new JsonValidator(new Dictionary<string, string> { ["x"] = "policy" }, options => options.CustomRules["policy"] = policy.ToJsonRule());
        Assert.Equal(valid, fluent.Validate(input).Count == 0);
    }

    [Fact]
    public void SpoofPolicyIsIndependentFromSyntaxAndSnapshotsWithOtherModes()
    {
        const string mixed = "admin@examрle.com";
        var policy = new EmailValidationRule().RfcCompliant();
        var snapshot = policy.ToJsonRule();
        policy.PreventSpoofing();
        Assert.False(policy.Passes(mixed));
        using var input = JsonDocument.Parse(JsonSerializer.Serialize(new { x = mixed }));
        var validator = new JsonValidator(new Dictionary<string, string> { ["x"] = "policy" }, options => options.CustomRules["policy"] = snapshot);
        Assert.Equal(0, validator.Validate(input.RootElement).Count);
        Assert.True(new EmailValidationRule().PreventSpoofing().Passes("test👨‍💻@domain.com"));
        Assert.False(new EmailValidationRule().RfcCompliant().PreventSpoofing().Passes("test👨‍💻@domain.com"));
        Assert.True(new EmailValidationRule().PreventSpoofing().Passes("not-an-email"));
        Assert.Equal("email:rfc,strict,dns,spoof,filter,filter_unicode", policy.Strict().ValidateMxRecord((_, _) => new([])).WithNativeValidation().WithNativeValidation(true).ToString());
    }
}
