using System.Security.Claims;
using System.Text.Json;
using LaravelDotnet.Auth;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeCanValidationRuleTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-can.json"))); var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MatchesPinnedCanValidationAndGateArguments(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement; var configuration = row.GetProperty("configuration");
        var trace = new List<(string Ability, bool? Result, object?[] Arguments)>();
        var gate = new Gate(() => configuration.GetProperty("guest").GetBoolean() ? null : new ClaimsPrincipal());
        if (configuration.GetProperty("defined").GetBoolean())
            foreach (var ability in new[] { "check", "update-company" }) gate.Define(ability, (_, _) => configuration.GetProperty("allowed").GetBoolean(), allowGuests: configuration.GetProperty("allowGuests").GetBoolean());
        gate.After((_, ability, result, arguments) => { trace.Add((ability, result, arguments.ToArray())); return null; });
        object[] Declaration(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString()!.Split('|').Cast<object>().ToArray(),
            JsonValueKind.Array => value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? (object)item.GetString()! : Builder(item)).ToArray(),
            _ => [Builder(value)]
        };
        CanValidationRule Builder(JsonElement descriptor) => Rule.Can(gate, descriptor.GetProperty("$can").GetString()!, descriptor.GetProperty("arguments").EnumerateArray().Select(FilePresenceValidationTests.Native).ToArray());
        var rules = row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => Declaration(property.Value));
        var validator = new FileValidator(rules, options =>
        {
            foreach (var name in new[] { "required", "array", "numeric" }) options.Messages[name] = "validation." + name;
            var messages = row.GetProperty("customMessages");
            if (messages.ValueKind == JsonValueKind.Object) foreach (var message in messages.EnumerateObject()) options.Messages[message.Name.Replace("Illuminate\\Validation\\Rules\\Can", typeof(CanValidationRule).FullName!, StringComparison.Ordinal)] = message.Value.GetString()!;
            var attributes = row.GetProperty("attributes");
            if (attributes.ValueKind == JsonValueKind.Object) foreach (var attribute in attributes.EnumerateObject()) options.Attributes[attribute.Name] = attribute.Value.GetString()!;
        });
        var input = FilePresenceValidationTests.Native(row.GetProperty("input")) as Dictionary<string, object?> ?? [];
        var errors = validator.Validate(input);
        Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Native Can case {number}: {json}");
        Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), errors.All());
        NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(row.GetProperty("errorMap")), errors.ToDictionary());
        var expected = row.GetProperty("trace").EnumerateArray().ToArray(); Assert.Equal(expected.Length, trace.Count);
        for (var index = 0; index < expected.Length; index++)
        {
            Assert.Equal(expected[index].GetProperty("ability").GetString(), trace[index].Ability);
            var result = expected[index].GetProperty("result"); Assert.Equal(result.ValueKind == JsonValueKind.Null ? (bool?)null : result.GetBoolean(), trace[index].Result);
            CompareArguments(expected[index].GetProperty("arguments"), trace[index].Arguments);
        }
    }

    private static void CompareArguments(JsonElement expected, object? actual)
    {
        if (expected.ValueKind == JsonValueKind.Object && expected.TryGetProperty("$object", out _)) { Assert.NotNull(actual); Assert.False(Arr.Accessible(actual)); return; }
        var native = FilePresenceValidationTests.Native(expected);
        if (Arr.Accessible(native))
        {
            Assert.True(Arr.Accessible(actual)); var first = Arr.Entries(native!).ToArray(); var second = Arr.Entries(actual!).ToArray();
            Assert.Equal(first.Select(pair => pair.Key), second.Select(pair => pair.Key));
            var values = expected.ValueKind == JsonValueKind.Array ? expected.EnumerateArray().ToArray() : expected.EnumerateObject().Select(property => property.Value).ToArray();
            for (var index = 0; index < values.Length; index++) CompareArguments(values[index], second[index].Value);
        }
        else NativeValidatedOutputTests.Compare(native, actual);
    }

    [Fact]
    public void DirectAndRegisteredRulesPreserveOriginalSubjectsAndResolveCurrentUserEachRun()
    {
        ClaimsPrincipal? principal = new ClaimsPrincipal(); var observed = new List<object?>();
        var gate = new Gate(() => principal).Define("select", (user, arguments) => { Assert.Same(principal, user); observed.Add(Assert.Single(arguments)); return true; });
        var direct = new CanValidationRule(gate, "select");
        var validator = new FileValidator(new Dictionary<string, object[]> { ["subject"] = [direct] });
        var registered = new FileValidator(new Dictionary<string, string> { ["subject"] = "authorize" }, options => options.CustomRules["authorize"] = direct.ToJsonRule());
        using var stream = new MemoryStream([1, 2, 3]); var upload = new FormFile(stream, 0, 3, "subject", "photo.txt");
        var model = new UnreadableModel();
        foreach (var subject in new object[] { upload, model, new DateOnly(2024, 1, 1) })
        {
            var input = new Dictionary<string, object?> { ["subject"] = subject };
            Assert.Same(subject, validator.Safe(input).Input("subject")); Assert.Same(subject, observed[^1]);
            Assert.Equal(0, registered.Validate(input).Count); Assert.Same(subject, observed[^1]);
        }
        principal = null; Assert.Single(validator.Validate(new Dictionary<string, object?> { ["subject"] = upload }).Get("subject")); Assert.Equal(6, observed.Count);
        Assert.False(new FileValidationRule().Rules(new CanValidationRule(new Gate(() => null), "unknown")).Passes(upload));
    }

    [Fact]
    public void CopiesConfiguredContainersAndKeepsNativeLeavesForPolicyArguments()
    {
        var model = new UnreadableModel(); var container = new List<object?> { model }; var calls = 0;
        var gate = new Gate(() => new ClaimsPrincipal()).Define("select", (_, arguments) =>
        {
            calls++; Assert.Equal(2, arguments.Count); Assert.Same(model, Assert.Single(Assert.IsAssignableFrom<IEnumerable<object?>>(arguments[0]))); Assert.Same(model, arguments[1]); return false;
        });
        var rule = new CanValidationRule(gate, "select", container); container.Add("changed");
        var validator = new FileValidator(new Dictionary<string, object[]> { ["rows.*.value"] = [rule] }, options => options.Messages["rows.*.value.can"] = "Denied :attribute.");
        var errors = validator.Validate(new Dictionary<string, object?> { ["rows"] = new[] { new Dictionary<string, object?> { ["value"] = model } } });
        Assert.Equal(new[] { "Denied rows.0.value." }, errors.Get("rows.0.value")); Assert.Equal(1, calls);
    }

    [Fact]
    public void NativePoliciesReceiveTheOriginalResourceAndKeepDenialDetailsPrivate()
    {
        var resource = new UnreadableModel(); var policy = new SubjectPolicy(resource);
        var gate = new Gate(() => new ClaimsPrincipal()).Policy(policy);
        var validator = new FileValidator(new Dictionary<string, object[]> { ["subject"] = [new CanValidationRule(gate, "select")] });
        var input = new Dictionary<string, object?> { ["subject"] = resource };
        Assert.Equal("The subject field contains an unauthorized value.", validator.Validate(input).First("subject")); Assert.Equal(1, policy.Calls);
        policy.Allowed = true; Assert.Same(resource, validator.Safe(input).Input("subject")); Assert.Equal(2, policy.Calls);
    }

    [Fact]
    public void RegisteredRulesUseCanonicalReplacersAndFullClassMessagesForUploads()
    {
        var gate = new Gate(() => new ClaimsPrincipal()).Define("select", (_, _) => false); var calls = 0;
        var validator = new FileValidator(new Dictionary<string, string> { ["subject"] = "authorize" }, options =>
        {
            options.CustomRules["authorize"] = new CanValidationRule(gate, "select").ToJsonRule();
            options.Messages["subject.can"] = "Short :attribute.";
            options.Messages["subject." + typeof(CanValidationRule).FullName] = "Full :attribute.";
            options.Replacers["can"] = context => { calls++; Assert.Empty(context.Parameters); return context.Message + " Replaced."; };
        });
        using var stream = new MemoryStream([1]); var file = new FormFile(stream, 0, 1, "subject", "photo.txt");
        Assert.Equal("Full subject. Replaced.", validator.Validate(new Dictionary<string, object?> { ["subject"] = file }).First("subject")); Assert.Equal(1, calls);
    }

    private sealed class SubjectPolicy(UnreadableModel expected) : IAuthorizationPolicy<UnreadableModel>
    {
        public bool Allowed { get; set; }
        public int Calls { get; private set; }
        public AuthorizationResponse? Authorize(ClaimsPrincipal? user, string ability, UnreadableModel resource, IReadOnlyList<object?> arguments)
        {
            Calls++; Assert.Same(expected, resource); Assert.Equal("select", ability); Assert.Empty(arguments);
            return Allowed ? AuthorizationResponse.Allow() : AuthorizationResponse.Deny("Private policy details");
        }
    }

    private sealed class UnreadableModel
    {
        public string Value => throw new InvalidOperationException("Native authorization must not inspect a model.");
        public override string ToString() => throw new InvalidOperationException("Native authorization must not stringify a model.");
    }
}
