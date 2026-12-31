using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;
using System.Text.Json;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeAnyOfTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-any-of.json"))); var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MatchesEveryPinnedUpstreamObservation(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        object Rule(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.String) return value.GetString()!;
            var rule = LaravelDotnet.Validation.Rule.AnyOf();
            foreach (var alternative in value.GetProperty("$anyOf").EnumerateArray())
            {
                if (alternative.ValueKind == JsonValueKind.String) rule.Or(alternative.GetString()!);
                else if (alternative.ValueKind == JsonValueKind.Array) rule.Or(alternative.EnumerateArray().Select(Rule).ToArray());
                else rule.Or(alternative.EnumerateObject().ToDictionary(property => property.Name, property => Rules(property.Value)));
            }
            return rule;
        }
        object[] Rules(JsonElement value) => value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(Rule).ToArray() : value.ValueKind == JsonValueKind.String ? value.GetString()!.Split('|').Cast<object>().ToArray() : [Rule(value)];
        var validator = new FileValidator(row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => Rules(property.Value)), options =>
        {
            options.Messages["required"] = "validation.required";
            if (row.GetProperty("customMessages").ValueKind == JsonValueKind.Object) foreach (var message in row.GetProperty("customMessages").EnumerateObject()) options.Messages[message.Name.Replace("Illuminate\\Validation\\Rules\\AnyOf", typeof(AnyOfValidationRule).FullName!, StringComparison.Ordinal)] = message.Value.GetString()!;
            if (row.GetProperty("attributes").ValueKind == JsonValueKind.Object) foreach (var attribute in row.GetProperty("attributes").EnumerateObject()) options.Attributes[attribute.Name] = attribute.Value.GetString()!;
        });
        var input = FilePresenceValidationTests.Native(row.GetProperty("input")) as Dictionary<string, object?> ?? [];
        if (row.TryGetProperty("runtimeError", out _)) { Assert.Throws<InvalidOperationException>(() => validator.Validate(input)); return; }
        var errors = validator.Validate(input);
        Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Native AnyOf case {number}: {json}");
        Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), errors.All());
        NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(row.GetProperty("errorMap")), errors.ToDictionary());
    }

    [Theory]
    [InlineData("taylor@laravel.com", true)]
    [InlineData("3c8ff5cb-4bc1-457b-a477-1833c477b254", true)]
    [InlineData("abc", false)]
    [InlineData(null, false)]
    [InlineData("", true)]
    public void PinnedBasicAlternativesRetainEmailAndPresenceCases(string? value, bool valid)
    {
        var rule = new AnyOfValidationRule("required|uuid:4", "required|email");
        var validator = new FileValidator(new Dictionary<string, object[]> { ["id"] = [rule] });
        Assert.Equal(valid, validator.Validate(new Dictionary<string, object?> { ["id"] = value }).Count == 0);
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?>()).Count);
    }

    [Fact]
    public void BranchesKeepOriginalUploadsAndIndependentDataAndShortCircuit()
    {
        using var stream = new MemoryStream("abc"u8.ToArray()); var file = new FormFile(stream, 0, 3, "photo", "note.txt"); var calls = 0;
        var rule = new AnyOfValidationRule().Or("file", new JsonValidationRule(context =>
        {
            calls++; Assert.Same(file, context.NativeValue); Assert.Same(file, context.GetNativeValue("0")); Assert.False(context.HasNativeValue("account"));
        })).Or(new JsonValidationRule(_ => throw new InvalidOperationException("Must short circuit.")));
        var validator = new FileValidator(new Dictionary<string, object[]> { ["photo"] = [rule] });
        Assert.Same(file, validator.Safe(new Dictionary<string, object?> { ["photo"] = file, ["account"] = 42 }).Input("photo"));
        Assert.Equal(1, calls); Assert.True(stream.CanRead); Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void NestedPoliciesChooseTaggedUnionShapesWithoutLeakingBranchErrors()
    {
        var shape = new AnyOfValidationRule().Or(new Dictionary<string, object[]>
        {
            ["type"] = ["required", new InRule("email")], ["email"] = ["required", new AnyOfValidationRule("email:rfc", "integer")]
        }).Or(new Dictionary<string, object[]> { ["type"] = ["required", new InRule("url")], ["url"] = ["required", "url:http,https"] });
        var validator = new FileValidator(new Dictionary<string, object[]> { ["data"] = [shape] });
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["data"] = new Dictionary<string, object?> { ["type"] = "email", ["email"] = "taylor@laravel.com" } }).Count);
        Assert.Equal("The data field is invalid.", Assert.Single(validator.Validate(new Dictionary<string, object?> { ["data"] = new Dictionary<string, object?> { ["type"] = "email", ["email"] = "bad" } }).All()));
    }

    [Fact]
    public void ConfigurationAndNestedPoliciesSnapshotOnceAndKeepLiveCallbacks()
    {
        var configured = 0; var callbacks = 0; var after = 0; var prepared = 0; JsonValidationOptions? captured = null;
        var nested = PasswordValidationRule.Min(3); var condition = new RequiredIfRule(() => { prepared++; return true; });
        var source = new AnyOfValidationRule().Or(condition, nested, "inspect");
        var snapshot = source.ToJsonRule(options =>
        {
            configured++; captured = options;
            options.CustomRules["inspect"] = new JsonValidationRule(context => { callbacks++; Assert.Equal("abc", context.NativeValue); });
            options.After.Add(context => { after++; Assert.Equal("abc", context.Input.GetProperty("0").GetString()); });
        });
        captured!.CustomRules.Clear(); nested.Max(0); source.Or("prohibited");
        var validator = new FileValidator(new Dictionary<string, object[]> { ["secret"] = [snapshot] });
        Assert.Equal(0, prepared); Assert.Equal(1, configured);
        for (var index = 0; index < 2; index++) Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["secret"] = "abc" }).Count);
        Assert.Equal(2, callbacks); Assert.Equal(2, after); Assert.Equal(2, prepared); Assert.Equal(1, configured);
    }

    [Fact]
    public void BranchDatabaseObjectsUseThePerCallVerifierAndSnapshotBuilderConditions()
    {
        var database = new ExistsRule("users", "email"); var source = new AnyOfValidationRule().Or(database);
        var snapshot = source.ToJsonRule(); database.Where("active", false); var verifier = new Presence();
        var validator = new FileValidator(new Dictionary<string, object[]> { ["address"] = [snapshot] });
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["address"] = "a@example.com" }, verifier).Count);
        Assert.Equal("a@example.com", Assert.Single(verifier.Values)); Assert.Empty(verifier.Extra!);
    }

    [Fact]
    public void ExcludedBranchFieldsRemainInTheOuterValidatedInputAndCallerData()
    {
        var branch = new AnyOfValidationRule().Or(new Dictionary<string, string> { ["profile.secret"] = "exclude", ["profile.name"] = "required" });
        var input = new Dictionary<string, object?> { ["data"] = new Dictionary<string, object?> { ["profile"] = new Dictionary<string, object?> { ["name"] = "Taylor", ["secret"] = "original" } } };
        var validator = new FileValidator(new Dictionary<string, object[]> { ["data"] = [branch] });
        Assert.Equal("original", validator.Safe(input).Input("data.profile.secret"));
        Assert.Equal("original", ((Dictionary<string, object?>)((Dictionary<string, object?>)input["data"]!)["profile"]!)["secret"]);
    }

    [Fact]
    public void ShapeAfterCallbacksRunOnceAndObserveAllBranchFields()
    {
        var configured = 0; var after = 0;
        var rule = new AnyOfValidationRule().Or(new Dictionary<string, string> { ["name"] = "required", ["surname"] = "required" }).ToJsonRule(options =>
        {
            configured++; options.After.Add(context => { after++; Assert.Equal("Taylor", context.Input.GetProperty("name").GetString()); Assert.Equal("Otwell", context.Input.GetProperty("surname").GetString()); });
        });
        var input = new Dictionary<string, object?> { ["data"] = new Dictionary<string, object?> { ["name"] = "Taylor", ["surname"] = "Otwell" } };
        Assert.Equal(0, new FileValidator(new Dictionary<string, object[]> { ["data"] = [rule] }).Validate(input).Count);
        using var json = JsonDocument.Parse("{\"data\":{\"name\":\"Taylor\",\"surname\":\"Otwell\"}}");
        Assert.Equal(0, new JsonValidator(new Dictionary<string, string> { ["data"] = "choice" }, options => options.CustomRules["choice"] = rule).Validate(json.RootElement).Count);
        Assert.Equal(1, configured); Assert.Equal(2, after);
    }

    [Fact]
    public void NativeBranchesInheritResolversAndRunConditionalChecksAgainstBranchData()
    {
        var dnsCalls = 0;
        var dns = new FileValidator(new Dictionary<string, object[]> { ["address"] = [new AnyOfValidationRule("active_url")] }, options =>
            options.ActiveUrlResolver = host => { dnsCalls++; Assert.Equal("example.com.", host); return true; });
        Assert.Equal(0, dns.Validate(new Dictionary<string, object?> { ["address"] = "https://example.com" }).Count); Assert.Equal(1, dnsCalls);
        var conditionalCalls = 0;
        var conditional = new AnyOfValidationRule("string").ToJsonRule(options => options.Sometimes("0", "min:4", context =>
        {
            conditionalCalls++; Assert.Equal("abc", context.Input.GetProperty("0").GetString()); Assert.False(context.Input.TryGetProperty("account", out _)); return true;
        }));
        var validator = new FileValidator(new Dictionary<string, object[]> { ["secret"] = [conditional] });
        Assert.Single(validator.Validate(new Dictionary<string, object?> { ["secret"] = "abc", ["account"] = 42 }).All()); Assert.Equal(1, conditionalCalls);
    }

    [Fact]
    public void NumericShapeKeysBehaveLikeAnOrderedScalarRuleList()
    {
        var policy = new AnyOfValidationRule().Or(new Dictionary<string, string> { ["0"] = "required", ["1"] = "string" });
        var validator = new FileValidator(new Dictionary<string, object[]> { ["value"] = [policy] });
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["value"] = "abc" }).Count);
        Assert.Single(validator.Validate(new Dictionary<string, object?> { ["value"] = 123 }).All());
    }

    [Fact]
    public void AlternativeDateChecksShareTheParentRunClock()
    {
        var clock = new CountingClock();
        var validator = new FileValidator(new Dictionary<string, object[]> { ["date"] = [new AnyOfValidationRule("date_equals:tomorrow", "date_equals:today")] }, options => options.Clock = clock);
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["date"] = "2030-01-01" }).Count); Assert.Equal(1, clock.Reads);
    }

    private sealed class CountingClock : TimeProvider
    {
        public int Reads { get; private set; }
        public override DateTimeOffset GetUtcNow() { Reads++; return new DateTimeOffset(2030, 1, 1, 12, 0, 0, TimeSpan.Zero); }
    }

    private sealed class Presence : IPresenceVerifier
    {
        public List<object?> Values { get; } = [];
        public IReadOnlyDictionary<string, object?>? Extra { get; private set; }
        public long GetCount(string collection, string column, object? value, object? excludeId = null, string? idColumn = null, IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null) { Values.Add(value); Extra = extra; return 1; }
        public long GetMultiCount<T>(string collection, string column, IEnumerable<T> values, IReadOnlyDictionary<string, object?>? extra = null, string? connectionName = null) => throw new InvalidOperationException("Unexpected multi-count.");
    }
}
