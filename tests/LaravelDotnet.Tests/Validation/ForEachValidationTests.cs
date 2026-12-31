using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class ForEachValidationTests
{
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "for-each-validation.json"))); var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }

    private static string Attribute(JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
    private static string NormalizeName(string value) => value.Replace(JsonValidator.ProtectNativeLiteralKey("."), "__dot__{placeholder}", StringComparison.Ordinal)
        .Replace(JsonValidator.ProtectNativeLiteralKey("*"), "__asterisk__{placeholder}", StringComparison.Ordinal);
    private static object? Normalize(object? value) => value is string text ? NormalizeName(text) : Arr.Accessible(value)
        ? Arr.Entries(value!).ToDictionary(pair => NormalizeName(pair.Key), pair => Normalize(pair.Value), StringComparer.Ordinal) : value;
    private static bool JsonRepresentable(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => value.EnumerateObject().All(property => !property.Name.StartsWith('$') && JsonRepresentable(property.Value)),
        JsonValueKind.Array => value.EnumerateArray().All(JsonRepresentable), _ => true
    };

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public Task CompilesOriginalRulesWithExactCallbackArgumentsAndGroups(int number, string json) => Verify(number, json, asynchronous: false);

    [Theory, MemberData(nameof(ReferenceCases))]
    public Task CompilesOriginalRulesThroughAsyncExecution(int number, string json) => Verify(number, json, asynchronous: true);

    private static async Task Verify(int number, string json, bool asynchronous)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var calls = new List<(int Id, string Attribute)>(); var nodes = new Dictionary<int, ForEachValidationRule>();
        object? Rule(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$forEach", out var idValue))
            {
                var id = idValue.GetInt32();
                if (!nodes.TryGetValue(id, out var node)) nodes[id] = node = new ForEachValidationRule(context =>
                {
                    calls.Add((id, NormalizeName(context.Attribute)));
                    var expected = row.GetProperty("trace")[calls.Count - 1];
                    Assert.Equal(id, expected.GetProperty("id").GetInt32()); Assert.Equal(NormalizeName(context.Attribute), Attribute(expected.GetProperty("attribute")));
                    NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(expected.GetProperty("value")), Normalize(context.Value), $"Case {number} callback value");
                    NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(expected.GetProperty("data")), Normalize(context.Data), $"Case {number} callback data");
                    NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(expected.GetProperty("context")), Normalize(context.Context), $"Case {number} callback context");
                    return Rule(expected.GetProperty("result"));
                });
                return node;
            }
            if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$conditional", out var conditional)) return new ConditionalValidationRules(conditional.GetProperty("condition").GetBoolean(), Rule(conditional.GetProperty("rules")), Rule(conditional.GetProperty("defaultRules")));
            if (value.ValueKind == JsonValueKind.Object) return value.EnumerateObject().ToDictionary(property => property.Name, property => Rule(property.Value));
            if (value.ValueKind == JsonValueKind.Array) return value.EnumerateArray().Select(Rule).ToArray();
            if (value.ValueKind == JsonValueKind.String) return value.GetString()!.Replace("__dot__{placeholder}", JsonValidator.ProtectNativeLiteralKey("."), StringComparison.Ordinal)
                .Replace("__asterisk__{placeholder}", JsonValidator.ProtectNativeLiteralKey("*"), StringComparison.Ordinal);
            return FilePresenceValidationTests.Native(value);
        }
        var rules = row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => Rule(property.Value));
        var input = FilePresenceValidationTests.Native(row.GetProperty("input"))!;
        var plan = new NativeRuleCompilation(NativeRuleCompilation.ProtectData(input)!).Compile(rules.ToDictionary(pair => NativeRuleCompilation.ProtectAttribute(pair.Key), pair => pair.Value));
        Assert.Equal(row.GetProperty("trace").EnumerateArray().Select(trace => (trace.GetProperty("id").GetInt32(), Attribute(trace.GetProperty("attribute")))), calls);
        NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(row.GetProperty("compiledRules")), Normalize(plan.Rules), $"Case {number} compiled rules");
        var expectedGroups = row.GetProperty("implicitAttributes").ValueKind == JsonValueKind.Object ? row.GetProperty("implicitAttributes").EnumerateObject().ToDictionary(property => property.Name, property => property.Value.EnumerateArray().Select(Attribute).ToArray()) : [];
        NativeValidatedOutputTests.Compare(expectedGroups, Normalize(plan.ImplicitAttributes), $"Case {number} implicit groups");
        calls.Clear();
        var validator = new FileValidator(rules, options =>
        {
            foreach (var name in new[] { "distinct", "numeric", "required", "array", "string", "integer", "min.numeric", "max.numeric", "in", "regex", "notregex", "not_regex", "accepted", "declined", "same" }) options.Messages[name] = "validation." + name;
            if (row.GetProperty("customMessages").ValueKind == JsonValueKind.Object) foreach (var message in row.GetProperty("customMessages").EnumerateObject()) options.Messages[message.Name] = message.Value.GetString()!;
            if (row.GetProperty("attributes").ValueKind == JsonValueKind.Object) foreach (var label in row.GetProperty("attributes").EnumerateObject()) options.Attributes[label.Name] = label.Value.GetString()!;
        });
        var errors = asynchronous ? await validator.ValidateAsync((Dictionary<string, object?>)input) : validator.Validate((Dictionary<string, object?>)input);
        Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), errors.All());
        NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(row.GetProperty("errorMap")), errors.ToDictionary(), $"Case {number} native errors");
        Assert.Equal(row.GetProperty("trace").EnumerateArray().Select(trace => (trace.GetProperty("id").GetInt32(), Attribute(trace.GetProperty("attribute")))), calls);
        if (!JsonRepresentable(row.GetProperty("input"))) return;
        calls.Clear();
        var jsonValidator = new JsonValidator(rules, options =>
        {
            foreach (var name in new[] { "distinct", "numeric", "required", "array", "string", "integer", "min.numeric", "max.numeric", "in", "regex", "notregex", "not_regex", "accepted", "declined", "same" }) options.Messages[name] = "validation." + name;
            if (row.GetProperty("customMessages").ValueKind == JsonValueKind.Object) foreach (var message in row.GetProperty("customMessages").EnumerateObject()) options.Messages[message.Name] = message.Value.GetString()!;
            if (row.GetProperty("attributes").ValueKind == JsonValueKind.Object) foreach (var label in row.GetProperty("attributes").EnumerateObject()) options.Attributes[label.Name] = label.Value.GetString()!;
        });
        NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(row.GetProperty("errorMap")), (asynchronous ? await jsonValidator.ValidateAsync(row.GetProperty("input")) : jsonValidator.Validate(row.GetProperty("input"))).ToDictionary(), $"Case {number} JSON errors");
    }

    [Fact]
    public void FactoriesRunBeforeValidationStopsAndRefreshForEveryInput()
    {
        var calls = 0; var maximum = 3;
        var validator = new FileValidator(new Dictionary<string, object?>
        {
            ["required"] = "required",
            ["items.*"] = new ForEachValidationRule(context => { calls++; return new object[] { "string", "max:" + maximum }; })
        }, options => options.StopOnFirstFailure = true);
        Assert.Single(validator.Validate(new Dictionary<string, object?> { ["items"] = new[] { "abc", "def" } }).All()); Assert.Equal(2, calls);
        var input = new Dictionary<string, object?> { ["required"] = true, ["items"] = new[] { "abc", "def" } };
        Assert.Equal(0, validator.Validate(input).Count); Assert.Equal(4, calls);
        maximum = 1; Assert.Single(validator.Validate(input).All()); Assert.Equal(6, calls);
    }

    [Fact]
    public void FactoriesReceiveOriginalUploadsAndValidatedOutputKeepsThemReadable()
    {
        using var stream = new MemoryStream("abc"u8.ToArray()); var file = new FormFile(stream, 0, 3, "document", "note.txt"); var calls = 0;
        var validator = new FileValidator(new Dictionary<string, object?>
        {
            ["documents.*"] = new ForEachValidationRule(context =>
            {
                calls++; Assert.Same(file, context.Value); Assert.Equal("documents.0", context.Attribute); Assert.Same(file, context.Data["documents.0"]);
                return new FileValidationRule().Extensions("txt");
            })
        });
        Assert.Same(file, validator.Safe(new Dictionary<string, object?> { ["documents"] = new[] { file } }).Input("documents.0"));
        Assert.Equal(1, calls); Assert.True(stream.CanRead); Assert.Equal(0, stream.Position);
    }

    [Fact]
    public void NestedConditionsReceiveTheFlattenedCompilationScope()
    {
        var conditions = 0;
        var validator = new JsonValidator(new Dictionary<string, object?>
        {
            ["items.*"] = new ForEachValidationRule(_ => new Dictionary<string, object?>
            {
                ["amount"] = new ConditionalValidationRules(data =>
                {
                    conditions++; Assert.True(data.ContainsKey("items.0.amount")); Assert.False(data.ContainsKey("items")); return true;
                }, "numeric|max:50", "nullable")
            })
        });
        using var input = JsonDocument.Parse("{\"items\":[{\"amount\":100}]}");
        Assert.Equal("The items.0.amount field must not be greater than 50.", Assert.Single(validator.Validate(input.RootElement).All())); Assert.Equal(1, conditions);
    }

    [Fact]
    public void LowercaseRegexAliasesRetainTheirLaravelMessageKeys()
    {
        var validator = new FileValidator(new Dictionary<string, object[]> { ["value"] = ["notregex:/foo/"] });
        Assert.Equal("validation.notregex", Assert.Single(validator.Validate(new Dictionary<string, object?> { ["value"] = "foo" }).All()));
    }

    [Fact]
    public void ArrayWrappedFactoriesRetainTheUpstreamSyntheticAttributeAndArrayRuleShape()
    {
        var attributes = new List<string>();
        var validator = new FileValidator(new Dictionary<string, object[]> { ["items.*"] = [new ForEachValidationRule(context => { attributes.Add(context.Attribute); return new object[] { "string", "min:3" }; })] });
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["items"] = new[] { "a" } }).Count);
        Assert.Equal(new[] { "0" }, attributes);
    }

    [Fact]
    public void NativeModelsRemainOpaqueAndDoNotSerializeNavigationProperties()
    {
        var model = new NativeModel();
        var validator = new FileValidator(new Dictionary<string, object?> { ["models.*"] = new ForEachValidationRule(context => { Assert.Same(model, context.Value); return "required"; }) });
        Assert.Same(model, validator.Safe(new Dictionary<string, object?> { ["models"] = new[] { model } }).Input("models.0"));
        Assert.Equal(0, model.GetterReads);
    }

    private sealed class NativeModel
    {
        public int GetterReads { get; private set; }
        public NativeModel Navigation { get { GetterReads++; return this; } }
    }
}
