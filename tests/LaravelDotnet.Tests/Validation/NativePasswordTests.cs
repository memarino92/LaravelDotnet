using System.Text.Json;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativePasswordTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-password.json"))); var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MatchesPinnedNativePassword(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement; var trace = new List<(string Value, int Threshold)>();
        object[] Declaration(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString()!.Split('|').Cast<object>().ToArray(),
            JsonValueKind.Array => value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? (object)item.GetString()! : Builder(item, row, trace)).ToArray(),
            _ => [Builder(value, row, trace)]
        };
        var rules = row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => Declaration(property.Value));
        var validator = new FileValidator(rules, options =>
        {
            foreach (var name in new[] { "templates", "customMessages" }) if (row.TryGetProperty(name, out var messages) && messages.ValueKind == JsonValueKind.Object) foreach (var message in messages.EnumerateObject())
            {
                if (name == "customMessages" && message.Name is "min" or "max" or "between") foreach (var key in options.Messages.Keys.Where(key => key.StartsWith(message.Name + ".", StringComparison.Ordinal)).ToArray()) options.Messages.Remove(key);
                options.Messages[message.Name.Replace("Illuminate\\Validation\\Rules\\Password", typeof(PasswordValidationRule).FullName!, StringComparison.Ordinal)] = message.Value.GetString()!;
            }
            if (row.TryGetProperty("attributes", out var attributes) && attributes.ValueKind == JsonValueKind.Object) foreach (var attribute in attributes.EnumerateObject()) options.Attributes[attribute.Name] = attribute.Value.GetString()!;
        });
        var input = FilePresenceValidationTests.Native(row.GetProperty("input")) as Dictionary<string, object?> ?? [];
        if (row.TryGetProperty("runtimeError", out _)) Assert.Throws<InvalidOperationException>(() => validator.Validate(input));
        else
        {
            var errors = validator.Validate(input);
            Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Native password case {number}: {json}");
            Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), errors.All());
            NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(row.GetProperty("errorMap")), errors.ToDictionary());
        }
        Assert.Equal(row.GetProperty("trace").EnumerateArray().Select(item => ((string)FilePresenceValidationTests.Native(item.GetProperty("value"))!, item.GetProperty("threshold").GetInt32())), trace);
    }

    [Fact]
    public void MatchesPinnedPolicyInspectionAndEnumeration()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-password.json")));
        foreach (var row in fixture.RootElement.GetProperty("inspections").EnumerateArray())
        {
            var policy = Builder(row.GetProperty("rule"), row, []);
            var expected = row.GetProperty("expected");
            switch (row.GetProperty("kind").GetString())
            {
                case "hint": Assert.Equal(expected.GetString(), policy.ToPasswordRulesString()); break;
                case "tokens": Assert.Equal(expected.EnumerateArray().Select(value => value.GetString()), policy.Cast<string>()); break;
                case "applied": Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(policy.AppliedRules())); break;
            }
        }
    }

    [Fact]
    public void NativeSnapshotsPreserveCallbacksAndRunCompromiseChecksAfterLocalSuccess()
    {
        var callbacks = 0; var after = 0; var breaches = 0;
        var policy = PasswordValidationRule.Min(3).Rules("inspect").Uncompromised((value, threshold) =>
        {
            breaches++; Assert.Equal("Ab1!", value); Assert.Equal(2, threshold); Assert.Equal(callbacks, after); return true;
        }, 2);
        var snapshot = policy.ToJsonRule(options => options.After.Add(_ => after++));
        var validator = new FileValidator(new Dictionary<string, object[]> { ["rows.*.secret"] = [snapshot] }, options =>
            options.CustomRules["inspect"] = new JsonValidationRule(context =>
            {
                callbacks++; Assert.Equal("Ab1!", context.NativeValue); Assert.Equal(42, context.GetNativeValue("account"));
            }));
        policy.Rules("max:0").Max(0);
        var input = new Dictionary<string, object?> { ["account"] = 42, ["rows"] = new[] { new Dictionary<string, object?> { ["secret"] = "Ab1!" } } };
        Assert.Equal(0, validator.Validate(input).Count); Assert.Equal(1, callbacks); Assert.Equal(1, after); Assert.Equal(1, breaches);
        var failing = new FileValidator(new Dictionary<string, object[]> { ["secret"] = [PasswordValidationRule.Min(8).Uncompromised((_, _) => throw new InvalidOperationException("Must not query."))] });
        Assert.Single(failing.Validate(new Dictionary<string, object?> { ["secret"] = "short" }).All());
    }

    [Fact]
    public void InspectionAndEnumerationRetainAdditionalRuleObjectsInDetachedSnapshots()
    {
        var callback = new JsonValidationRule(_ => { }); var policy = PasswordValidationRule.Required(PasswordValidationRule.Min(3)).Max(9).Rules(callback);
        var state = policy.AppliedRules(); var tokens = policy.ToArray(); policy.Rules("confirmed").Max(12);
        Assert.Equal(9, state["max"]); Assert.Same(callback, Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<object>>(state["customRules"])));
        Assert.Equal(new object[] { "required", "string", "min:3", "max:9", callback }, tokens);
        Assert.Equal(policy.ToArray(), ((System.Collections.IEnumerable)policy).Cast<object>().ToArray());
    }

    private static PasswordValidationRule Builder(JsonElement descriptor, JsonElement row, List<(string Value, int Threshold)> trace)
    {
        var state = descriptor.GetProperty("$password");
        var policy = new PasswordValidationRule(state.GetProperty("min").GetInt32());
        if (state.GetProperty("max").ValueKind != JsonValueKind.Null) policy.Max(state.GetProperty("max").GetInt32());
        if (state.GetProperty("mixedCase").GetBoolean()) policy.MixedCase();
        if (state.GetProperty("letters").GetBoolean()) policy.Letters();
        if (state.GetProperty("numbers").GetBoolean()) policy.Numbers();
        if (state.GetProperty("symbols").GetBoolean()) policy.Symbols();
        if (state.GetProperty("required").GetBoolean()) PasswordValidationRule.Required(policy);
        if (state.GetProperty("sometimes").GetBoolean()) PasswordValidationRule.Sometimes(policy);
        if (state.GetProperty("uncompromised").GetBoolean())
        {
            var counts = row.GetProperty("counts").ValueKind == JsonValueKind.Object ? row.GetProperty("counts").EnumerateObject().ToDictionary(item => item.Name, item => item.Value.GetInt32()) : [];
            policy.Uncompromised((value, threshold) => { trace.Add((value, threshold)); return counts.GetValueOrDefault(value) <= threshold; }, state.GetProperty("compromisedThreshold").GetInt32());
        }
        return policy.Rules(state.GetProperty("customRules").EnumerateArray().Select(value => value.ValueKind == JsonValueKind.String ? (object)value.GetString()! : new JsonValidationRule(context =>
        {
            if (context.NativeValue is not string text || text != "aa") context.Fail(value.GetProperty("$passwordCallback").GetString() == "closure" ? "Custom rule closure failed" : "Custom rule object failed");
        })).ToArray());
    }
}
