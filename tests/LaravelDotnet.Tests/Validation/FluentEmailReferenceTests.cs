using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class FluentEmailReferenceTests
{
    public static IEnumerable<object[]> LaravelCases()
    {
        using var document = ReadFixture();
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(LaravelCases))]
    public void MatchesPinnedEmailBuilderAssertionsAndRuntime(int number, string json)
    {
        using var document = JsonDocument.Parse(json);
        var row = document.RootElement;
        var valid = row.GetProperty("valid").GetBoolean();
        var rules = JsonSerializer.Deserialize<Dictionary<string, string>>(row.GetProperty("rules").GetRawText())!;
        var input = row.GetProperty("input");
        void Configure(JsonValidationOptions options)
        {
            options.Attributes["my_email"] = "my email";
            if (row.TryGetProperty("customMessage", out var message)) options.Messages["my_email.email"] = message.GetString()!;
        }
        var errors = new JsonValidator(rules, Configure).Validate(input);
        if (row.TryGetProperty("messages", out var messages)) Assert.Equal(messages.EnumerateArray().Select(message => message.GetString()), errors.All());
        Assert.True(valid == (errors.Count == 0), $"Email declaration reference case {number}: {input}");
        var flags = row.GetProperty("policy");
        if (flags.ValueKind == JsonValueKind.Null) return;
        var policy = new EmailValidationRule();
        if (flags.GetProperty("preventSpoofing").GetBoolean()) policy.PreventSpoofing();
        if (flags.GetProperty("rfcCompliant").GetBoolean()) policy.RfcCompliant();
        if (flags.GetProperty("strictRfcCompliant").GetBoolean()) policy.Strict();
        if (flags.GetProperty("nativeValidation").GetBoolean()) policy.WithNativeValidation();
        if (flags.GetProperty("nativeValidationWithUnicodeAllowed").GetBoolean()) policy.WithNativeValidation(true);
        if (row.TryGetProperty("additionalRules", out var additional)) policy.Rules(additional.EnumerateArray().Select(rule => rule.GetString()!).ToArray());
        Assert.Equal(rules["my_email"], policy.ToString());
        var validator = new JsonValidator(new Dictionary<string, string> { ["my_email"] = "policy" }, options => { Configure(options); options.CustomRules["policy"] = policy.ToJsonRule(); });
        var fluentErrors = validator.Validate(input);
        if (row.TryGetProperty("messages", out var expectedMessages)) Assert.Equal(expectedMessages.EnumerateArray().Select(message => message.GetString()), fluentErrors.All());
        Assert.True(valid == (fluentErrors.Count == 0), $"Email builder reference case {number}: {input}");
    }

    [Fact]
    public void PreservesTheSingleDocumentedSourceRuntimeDisagreement()
    {
        using var document = ReadFixture();
        var row = Assert.Single(document.RootElement.GetProperty("cases").EnumerateArray(), row => row.GetProperty("upstreamExpected").GetBoolean() != row.GetProperty("valid").GetBoolean());
        Assert.Equal("testEmailsThatFailWithNativeValidationAndRfcCompliant", row.GetProperty("source").GetString());
        Assert.Equal(" space@domain.com", row.GetProperty("input").GetProperty("my_email").GetString());
        Assert.Equal("email:rfc", row.GetProperty("rules").GetProperty("my_email").GetString());
        Assert.True(row.GetProperty("valid").GetBoolean());
        Assert.False(row.GetProperty("upstreamExpected").GetBoolean());
    }

    private static JsonDocument ReadFixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "fluent-email-validation.json")));
}
