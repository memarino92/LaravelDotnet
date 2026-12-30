using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class EmailValidationTests
{
    public static IEnumerable<object[]> LaravelCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "email-validation.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray())
            yield return [++index, row.GetProperty("input").GetRawText(), row.GetProperty("rules").GetRawText(), row.GetProperty("valid").GetBoolean()];
    }

    [Theory]
    [MemberData(nameof(LaravelCases))]
    public void MatchesPinnedLaravelEmailCasesAndSyntaxMatrix(int caseNumber, string input, string declarations, bool valid)
    {
        using var document = JsonDocument.Parse(input);
        var rules = JsonSerializer.Deserialize<Dictionary<string, string>>(declarations)!;
        var validator = new JsonValidator(rules, options =>
            options.EmailValidators[@"Egulias\EmailValidator\Validation\NoRFCWarningsValidation"] = value => new EmailValidationRule().Strict().Passes(value));
        Assert.True(valid == (validator.Validate(document.RootElement).Count == 0), $"Email reference case {caseNumber}: {input} / {declarations}");
    }

    [Fact]
    public void FluentPoliciesAccumulateInCanonicalOrderAndSnapshot()
    {
        var builder = new EmailValidationRule().WithNativeValidation(true).RfcCompliant();
        var snapshot = builder.ToJsonRule();
        builder.When(true, rule => rule.Strict()).Unless(false, rule => rule.WithNativeValidation());
        Assert.Equal("email:rfc,strict,filter,filter_unicode", builder.ToString());
        Assert.False(builder.Passes("\"foo\"@example.com"));
        var validator = new JsonValidator(new Dictionary<string, string> { ["x"] = "syntax" }, options => options.CustomRules["syntax"] = snapshot);
        using var input = JsonDocument.Parse("{\"x\":\"\\\"foo\\\"@example.com\"}");
        Assert.Equal(0, validator.Validate(input.RootElement).Count);
        Assert.Throws<ArgumentNullException>(() => builder.When(true, null!));
    }

    [Fact]
    public void CustomStrategiesAreDistinctSnapshotsAndReceiveOriginalInputAfterCommonGuards()
    {
        JsonValidationOptions? configuration = null;
        var seen = new List<string>();
        var validator = new JsonValidator(new Dictionary<string, string> { ["x"] = "email:company,company" }, options =>
        {
            configuration = options;
            options.EmailValidators["company"] = value => { seen.Add(value); return true; };
        });
        configuration!.EmailValidators["company"] = _ => false;
        foreach (var value in new[] { "original input", "x\r@example.com", new string('x', 255) })
        {
            using var input = JsonDocument.Parse(JsonSerializer.Serialize(new { x = value }));
            Assert.Equal(value == "original input" ? 0 : 1, validator.Validate(input.RootElement).Count);
        }
        Assert.Equal(new[] { "original input" }, seen);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CanonicalMessagesLabelsAndPresenceApplyToBothEntryPoints(bool fluent)
    {
        var validator = new JsonValidator(new Dictionary<string, string> { ["x"] = "nullable|" + (fluent ? "syntax" : "email") }, options =>
        {
            options.CustomRules["syntax"] = new EmailValidationRule().ToJsonRule();
            options.Attributes["x"] = "contact";
            options.Messages["email"] = "Invalid :attribute.";
        });
        using var invalid = JsonDocument.Parse("{\"x\":\"invalid\"}");
        Assert.Equal("Invalid contact.", validator.Validate(invalid.RootElement).First("x"));
        foreach (var json in new[] { "{}", "{\"x\":\"\"}", "{\"x\":null}" })
        {
            using var input = JsonDocument.Parse(json);
            Assert.Equal(0, validator.Validate(input.RootElement).Count);
        }
    }

    [Fact]
    public void LengthGuardsUseUtf8AndMalformedUtf16FailsWithoutThrowing()
    {
        Assert.False(new EmailValidationRule().Passes("a" + (char)0xd800 + "@example.com"));
        Assert.True(new EmailValidationRule().Passes(new string('a', 64) + "@example.com"));
        Assert.False(new EmailValidationRule().Strict().Passes(new string('a', 65) + "@example.com"));
        Assert.True(new EmailValidationRule().WithNativeValidation(true).Passes(new string('é', 64) + "@example.com"));
        Assert.False(new EmailValidationRule().Passes(new string('é', 122) + "@example.com"));
        Assert.Throws<InvalidOperationException>(() => new JsonValidator(new Dictionary<string, string> { ["x"] = "email:dns" }));
        Assert.Throws<NotSupportedException>(() => new JsonValidator(new Dictionary<string, string> { ["x"] = "email:spoof" }));
    }
}
