using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class PasswordReferenceTests
{
    public static IEnumerable<object[]> LaravelCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "password-validation.json")));
        var index = 0;
        foreach (var row in document.RootElement.GetProperty("cases").EnumerateArray()) yield return [++index, row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(LaravelCases))]
    public void MatchesPinnedPasswordAssertionsAndMessageOrder(int number, string json)
    {
        using var document = JsonDocument.Parse(json);
        var row = document.RootElement;
        var state = row.GetProperty("policy");
        var policy = new PasswordValidationRule(state.GetProperty("min").GetInt32());
        if (state.GetProperty("max").ValueKind != JsonValueKind.Null) policy.Max(state.GetProperty("max").GetInt32());
        if (state.GetProperty("mixedCase").GetBoolean()) policy.MixedCase();
        if (state.GetProperty("letters").GetBoolean()) policy.Letters();
        if (state.GetProperty("numbers").GetBoolean()) policy.Numbers();
        if (state.GetProperty("symbols").GetBoolean()) policy.Symbols();
        if (state.GetProperty("required").GetBoolean()) PasswordValidationRule.Required(policy);
        if (state.GetProperty("sometimes").GetBoolean()) PasswordValidationRule.Sometimes(policy);
        if (state.GetProperty("uncompromised").GetBoolean())
            policy.Uncompromised((_, threshold) => row.GetProperty("breachCount").GetInt32() <= threshold, state.GetProperty("compromisedThreshold").GetInt32());
        var extra = state.GetProperty("customRules").EnumerateArray().Select(rule => rule.ValueKind == JsonValueKind.String ? (object)rule.GetString()! : Callback(rule.GetProperty("callback").GetString()!)).ToArray();
        policy.Rules(extra);
        var attribute = row.GetProperty("attribute").GetString()!;
        var validator = new JsonValidator(new Dictionary<string, string> { [attribute] = row.GetProperty("declaration").GetString()! }, options =>
        {
            options.CustomRules["policy"] = policy.ToJsonRule();
            foreach (var name in new[] { "string", "required", "confirmed", "min.string", "max.string", "password.mixed", "password.letters", "password.symbols", "password.numbers", "password.uncompromised" })
            {
                var custom = row.GetProperty("customMessages");
                if (custom.ValueKind == JsonValueKind.Object && custom.TryGetProperty(name.Split('.')[0], out _)) continue;
                options.Messages[name] = "validation." + name;
            }
            if (row.GetProperty("customMessages").ValueKind == JsonValueKind.Object)
                foreach (var message in row.GetProperty("customMessages").EnumerateObject()) options.Messages[message.Name] = message.Value.GetString()!;
        });
        var errors = validator.Validate(row.GetProperty("input"));
        Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Password reference case {number} ({row.GetProperty("source")}): {row.GetProperty("input")}");
        var expected = row.GetProperty("messages");
        if (expected.ValueKind == JsonValueKind.Array) Assert.Empty(errors.All());
        else
        {
            Assert.Equal(expected.EnumerateObject().SelectMany(field => field.Value.EnumerateArray()).Select(message => message.GetString()), errors.All());
            Assert.Equal(expected.EnumerateObject().Select(field => field.Name), errors.ToDictionary().Keys);
        }
    }

    private static JsonValidationRule Callback(string kind) => new(context =>
    {
        if (context.Value.ValueKind != JsonValueKind.String || context.Value.GetString() != "aa")
            context.Fail(kind == "closure" ? "Custom rule closure failed" : "Custom rule object failed");
    });
}
