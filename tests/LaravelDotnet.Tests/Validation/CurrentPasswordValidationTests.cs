using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class CurrentPasswordValidationTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "current-password.json")));
        var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }

    private static object? RuleValue(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            if (value.TryGetProperty("$currentPassword", out var guard)) return guard.ValueKind == JsonValueKind.Null ? Rule.CurrentPassword() : Rule.CurrentPassword().Guard(guard.GetString()!);
            if (value.TryGetProperty("$when", out var condition)) return new ConditionalValidationRules(condition.GetBoolean(), RuleValue(value.GetProperty("rules")));
            if (value.TryGetProperty("$forEach", out var nested)) return new ForEachValidationRule(_ => RuleValue(nested));
            return value.EnumerateObject().ToDictionary(property => property.Name, property => RuleValue(property.Value), StringComparer.Ordinal);
        }
        return value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(RuleValue).ToArray() : FilePresenceValidationTests.Native(value);
    }

    private sealed class ReferenceVerifier(JsonElement row) : ICurrentPasswordVerifier
    {
        public int Calls { get; private set; }
        public ValueTask<bool> VerifyAsync(object? value, string? guard, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var calls = row.GetProperty("trace").EnumerateArray().Where(call => call.GetProperty("role").GetString() == "auth" && call.GetProperty("method").GetString() == "guard").ToArray();
            Assert.True(Calls < calls.Length); Assert.Equal(calls[Calls++].GetProperty("arguments")[0].GetString(), guard);
            var hashCalls = row.GetProperty("trace").EnumerateArray().Where(call => call.GetProperty("role").GetString() == "hash" && call.GetProperty("method").GetString() == "check").ToArray();
            if (hashCalls.Length > 0) NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(hashCalls[Calls - 1].GetProperty("arguments")[0]), value);
            var auth = row.GetProperty("auth");
            return ValueTask.FromResult(!auth.GetProperty("guest").GetBoolean() && auth.TryGetProperty("matches", out var matches) && matches.GetBoolean());
        }
        public void VerifyCount() => Assert.Equal(row.GetProperty("trace").EnumerateArray().Count(call => call.GetProperty("role").GetString() == "auth" && call.GetProperty("method").GetString() == "guard"), Calls);
    }

    [Theory, MemberData(nameof(ReferenceCases))]
    public async Task MatchesOriginalGuestPasswordGuardAndPresenceBehavior(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var rules = Assert.IsType<Dictionary<string, object?>>(RuleValue(row.GetProperty("rules")));
        var input = FilePresenceValidationTests.Native(row.GetProperty("input")) as Dictionary<string, object?> ?? [];
        var expected = FilePresenceValidationTests.Native(row.GetProperty("errors"));
        var verifier = new ReferenceVerifier(row);
        var native = new FileValidator(rules, options => { options.CurrentPasswordVerifier = verifier; options.Messages["current_password"] = "validation.current_password"; options.Messages["string"] = "validation.string"; });
        var errors = await native.ValidateAsync(input);
        Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Case {number}: {json}");
        NativeValidatedOutputTests.Compare(expected, errors.ToDictionary(), $"Native case {number}"); verifier.VerifyCount();
        verifier = new ReferenceVerifier(row);
        var validator = new JsonValidator(rules, options => { options.CurrentPasswordVerifier = verifier; options.Messages["current_password"] = "validation.current_password"; options.Messages["string"] = "validation.string"; });
        NativeValidatedOutputTests.Compare(expected, (await validator.ValidateAsync(row.GetProperty("input"))).ToDictionary(), $"JSON case {number}"); verifier.VerifyCount();
        if (rules.Values.All(value => value is string))
        {
            verifier = new ReferenceVerifier(row);
            var raw = new JsonValidator(rules.ToDictionary(pair => pair.Key, pair => (string)pair.Value!), options => { options.CurrentPasswordVerifier = verifier; options.Messages["current_password"] = "validation.current_password"; options.Messages["string"] = "validation.string"; });
            NativeValidatedOutputTests.Compare(expected, (await raw.ValidateAsync(row.GetProperty("input"))).ToDictionary(), $"Raw JSON case {number}"); verifier.VerifyCount();
        }
    }

    private sealed class CallbackVerifier(Func<object?, string?, CancellationToken, ValueTask<bool>> callback) : ICurrentPasswordVerifier
    { public ValueTask<bool> VerifyAsync(object? value, string? guard, CancellationToken cancellationToken = default) => callback(value, guard, cancellationToken); }

    [Fact]
    public async Task MissingServicesAreLazyAndBuilderStateIsCaptured()
    {
        var bare = new JsonValidator(new Dictionary<string, string> { ["password"] = "current_password" });
        using var missing = JsonDocument.Parse("{}"); using var input = JsonDocument.Parse("{\"password\":\"value\"}");
        Assert.Equal(0, (await bare.ValidateAsync(missing.RootElement)).Count);
        Assert.Contains("ICurrentPasswordVerifier", (await Assert.ThrowsAsync<InvalidOperationException>(() => bare.ValidateAsync(input.RootElement).AsTask())).Message);
        var policy = Rule.CurrentPassword().Guard("api\\\",guard"); var calls = 0;
        var validator = new FileValidator(new Dictionary<string, object[]> { ["password"] = [policy] }, options => options.CurrentPasswordVerifier = new CallbackVerifier((value, guard, _) =>
        { calls++; Assert.Equal("api\\\",guard", guard); Assert.Equal("value", value); return ValueTask.FromResult(true); }));
        policy.Guard("changed");
        Assert.Equal(0, (await validator.ValidateAsync(new Dictionary<string, object?> { ["password"] = "value" })).Count);
        Assert.Throws<InvalidOperationException>(() => validator.Validate(new Dictionary<string, object?> { ["password"] = "value" })); Assert.Equal(1, calls);
    }

    [Theory, InlineData(false), InlineData(true)]
    public async Task VerifierFlowsThroughNativePasswordPoliciesAndAlternatives(bool native)
    {
        var calls = 0;
        var verifier = new CallbackVerifier(async (value, guard, token) =>
        { await Task.Yield(); token.ThrowIfCancellationRequested(); Assert.Equal("web", guard); Assert.Equal("value", value); calls++; return true; });
        var policy = new AnyOfValidationRule().Or(PasswordValidationRule.Min(3).Rules(Rule.CurrentPassword().Guard("web")));
        if (native)
        {
            var validator = new FileValidator(new Dictionary<string, object[]> { ["secret"] = [policy] }, options => options.CurrentPasswordVerifier = verifier);
            Assert.Equal(0, (await validator.ValidateAsync(new Dictionary<string, object?> { ["secret"] = "value" })).Count);
        }
        else
        {
            var validator = new JsonValidator(new Dictionary<string, string> { ["secret"] = "policy" }, options => { options.CurrentPasswordVerifier = verifier; options.CustomRules["policy"] = policy.ToJsonRule(); });
            using var input = JsonDocument.Parse("{\"secret\":\"value\"}"); Assert.Equal(0, (await validator.ValidateAsync(input.RootElement)).Count);
        }
        Assert.Equal(1, calls);
    }
}
