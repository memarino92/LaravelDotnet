using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class ArrayKeysValidationRuleTests
{
    private enum ArrayKeys { [JsonStringEnumMemberName("key_1")] key_1, [JsonStringEnumMemberName("key_2")] key_2, [JsonStringEnumMemberName("key_3")] key_3 }
    private enum ArrayKeysBacked { [JsonStringEnumMemberName("key_1")] key_1, [JsonStringEnumMemberName("key_2")] key_2, [JsonStringEnumMemberName("key_3")] key_3 }
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "array-key-builder.json")));
    public static IEnumerable<object[]> ReferenceCases() => Cases("cases");
    public static IEnumerable<object[]> OutputCases() => Cases("outputs");
    private static IEnumerable<object[]> Cases(string name)
    {
        using var fixture = Fixture(); var number = 0;
        foreach (var row in fixture.RootElement.GetProperty(name).EnumerateArray()) yield return [++number, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MatchesPinnedArrayKeyBuilder(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement; var state = new DecodeState(); var validator = Validator(row, state);
        Assert.Empty(state.Trace); var input = Input(row, state);
        if (row.TryGetProperty("runtimeError", out _)) Assert.Throws<InvalidOperationException>(() => validator.Validate(input));
        else if (row.TryGetProperty("argumentError", out var argumentError)) Assert.Equal(argumentError.GetString(), Assert.Throws<ArgumentException>(() => validator.Validate(input)).Message);
        else
        {
            var errors = validator.Validate(input);
            Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Array-key builder case {number}: {json}");
            Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), errors.All().Select(NormalizeMarkers));
            NativeValidatedOutputTests.Compare(state.Native(row.GetProperty("errorMap")), errors.ToDictionary().ToDictionary(pair => pair.Key, pair => pair.Value.Select(NormalizeMarkers).ToArray()));
        }
        Assert.Equal(row.GetProperty("trace").EnumerateArray().Select(value => (value.GetProperty("id").GetString(), value.GetProperty("text").GetString())), state.Trace);
    }

    [Theory]
    [MemberData(nameof(OutputCases))]
    public void MatchesPinnedArrayKeyValidatedOutput(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement; var state = new DecodeState(); var validator = Validator(row, state); var input = Input(row, state); var prune = row.GetProperty("prune").GetBoolean();
        if (row.TryGetProperty("errors", out var errors)) NativeValidatedOutputTests.Compare(state.Native(errors), Assert.Throws<ValidationException>(() => validator.Validated(input, prune)).Errors, $"Array-key output {number}");
        else NativeValidatedOutputTests.Compare(state.Native(row.GetProperty("expected")), validator.Validated(input, prune), $"Array-key output {number}");
    }

    [Fact]
    public void MatchesEveryPinnedArrayKeyStringObservation()
    {
        using var fixture = Fixture();
        foreach (var row in fixture.RootElement.GetProperty("strings").EnumerateArray())
        {
            var state = new DecodeState(); Assert.Equal(row.GetProperty("expected").GetString(), state.Builder(row.GetProperty("rule")).ToString());
            Assert.Equal(row.GetProperty("trace").EnumerateArray().Select(value => (value.GetProperty("id").GetString(), value.GetProperty("text").GetString())), state.Trace);
        }
    }

    [Fact]
    public void ReplacersReceiveThePinnedArrayKeyFailureParameters()
    {
        using var fixture = Fixture(); var cases = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray())
        {
            if (!row.TryGetProperty("failed", out var failed) || failed.ValueKind != JsonValueKind.Object) continue;
            var expected = failed.EnumerateObject().Where(field => field.Value.TryGetProperty("ArrayKeys", out _)).ToDictionary(field => field.Name, field => field.Value.GetProperty("ArrayKeys").EnumerateArray().Select(value => value.ValueKind == JsonValueKind.Null ? null : value.GetString()).ToArray());
            if (expected.Count == 0) continue;
            var state = new DecodeState(); var observed = new Dictionary<string, string?[]>();
            var validator = Validator(row, state, context => observed.Add(context.Attribute, context.Parameters.ToArray()));
            validator.Validate(Input(row, state)); Assert.Equal(expected.Keys, observed.Keys);
            foreach (var pair in expected) Assert.Equal(pair.Value, observed[pair.Key]); cases++;
        }
        Assert.True(cases > 0);
    }

    private static Dictionary<string, object?> Input(JsonElement row, DecodeState state) => state.Native(row.GetProperty("input")) as Dictionary<string, object?> ?? [];
    private static string NormalizeMarkers(string message) => System.Text.RegularExpressions.Regex.Replace(message, @"__(dot|asterisk)__[a-f0-9]{32}", "__$1__{placeholder}");
    private static FileValidator Validator(JsonElement row, DecodeState state, Action<JsonValidationMessageContext>? observe = null)
    {
        object[] Declaration(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString()!.Split('|').Cast<object>().ToArray(),
            JsonValueKind.Array => value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? (object)item.GetString()! : state.Builder(item)).ToArray(),
            _ => [state.Builder(value)]
        };
        return new FileValidator(row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => Declaration(property.Value)), options =>
        {
            foreach (var name in new[] { "array_keys", "file" }) options.Messages[name] = "validation." + name;
            foreach (var name in new[] { "templates", "customMessages" }) if (row.TryGetProperty(name, out var messages) && messages.ValueKind == JsonValueKind.Object) foreach (var message in messages.EnumerateObject()) options.Messages[message.Name] = message.Value.GetString()!;
            if (row.TryGetProperty("attributes", out var attributes) && attributes.ValueKind == JsonValueKind.Object) foreach (var attribute in attributes.EnumerateObject()) options.Attributes[attribute.Name] = attribute.Value.GetString()!;
            if (observe is not null) options.Replacers["array_keys"] = context => { observe(context); return context.Message; };
        });
    }

    [Fact]
    public void CapturesKeyContainersAndPreparesEveryWildcardBeforeFieldCallbacks()
    {
        var text = new MutableText { Value = "photo" }; var keys = new List<object?> { text }; var source = new KeyCollection(keys);
        var rule = new ArrayKeysValidationRule(source); keys.Add("extra"); Assert.Equal(1, source.Calls); Assert.Equal(0, text.Calls);
        var expectedCalls = 2;
        var validator = new FileValidator(new Dictionary<string, object[]>
        {
            ["probe"] = [new JsonValidationRule(_ => { Assert.Equal(expectedCalls, text.Calls); text.Value = "copy"; })],
            ["groups.*"] = [rule]
        });
        using var stream = new MemoryStream([1, 2, 3]); var file = new Microsoft.AspNetCore.Http.FormFile(stream, 0, 3, "photo", "photo.txt");
        var input = new Dictionary<string, object?> { ["probe"] = true, ["groups"] = new[] { new Dictionary<string, object?> { ["photo"] = file }, new Dictionary<string, object?> { ["photo"] = file } } };
        var output = validator.Safe(input, excludeUnvalidatedArrayKeys: true); Assert.Same(file, output.Input("groups.0.photo")); Assert.Same(file, output.Input("groups.1.photo")); Assert.Equal(2, text.Calls);
        expectedCalls = 4; Assert.Equal(2, validator.Validate(input).Count); Assert.Equal(4, text.Calls); Assert.Equal(1, source.Calls);
        Assert.Equal(0, stream.Position); Assert.True(stream.CanRead);
        Assert.False(new FileValidationRule().Rules(rule).Passes(file));
        Assert.Throws<ArgumentNullException>(() => new ArrayKeysValidationRule(null!));
    }

    private sealed class KeyCollection(List<object?> keys) : IArrayable
    {
        public int Calls { get; private set; }
        public object ToArrayValue() { Calls++; return keys; }
    }
    private sealed class MutableText
    {
        public string Value { get; set; } = ""; public int Calls { get; private set; }
        public override string ToString() { Calls++; return Value; }
    }

    private sealed class DecodeState
    {
        private readonly Dictionary<string, object> texts = [];
        public List<(string? Id, string? Text)> Trace { get; } = [];
        public ArrayKeysValidationRule Builder(JsonElement descriptor)
        {
            var source = descriptor.GetProperty("$arrayKeys");
            var keys = source.ValueKind == JsonValueKind.Array ? source.EnumerateArray().Select(Native).ToArray() : source.EnumerateObject().Select(property => Native(property.Value)).ToArray();
            return new ArrayKeysValidationRule((object)keys);
        }
        public object? Native(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Object)
            {
                if (value.TryGetProperty("$keyText", out var text))
                {
                    var id = value.GetProperty("id").GetString()!;
                    if (!texts.TryGetValue(id, out var instance)) texts[id] = instance = new ObservedText(text.GetString()!, value.GetProperty("toggle").GetBoolean(), rendered => Trace.Add((id, rendered)));
                    return instance;
                }
                if (value.TryGetProperty("$keyEnum", out var type)) return type.GetString() == "ArrayKeys" ? (object)Enum.Parse<ArrayKeys>(value.GetProperty("case").GetString()!) : Enum.Parse<ArrayKeysBacked>(value.GetProperty("case").GetString()!);
                if (!value.EnumerateObject().Any(property => property.Name.StartsWith('$'))) return value.EnumerateObject().ToDictionary(property => property.Name, property => Native(property.Value));
            }
            if (value.ValueKind == JsonValueKind.Array) return value.EnumerateArray().Select(Native).ToArray();
            return FilePresenceValidationTests.Native(value);
        }
    }
    private sealed class ObservedText(string text, bool toggle, Action<string> observe)
    {
        public override string ToString() { var result = text; observe(result); if (toggle) text = result == "key_1" ? "key_2" : "key_1"; return result; }
    }
}
