using System.Text.Json;
using LaravelDotnet.Validation;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeDimensionsValidationTests
{
    private enum DimensionEnum { Invalid }
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-dimensions.json")));
    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = Fixture(); var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MatchesPinnedNativeDimensionObjects(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement; var state = new DecodeState();
        object[] Declaration(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString()!.Split('|').Cast<object>().ToArray(),
            JsonValueKind.Array => value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? (object)item.GetString()! : state.Builder(item)).ToArray(),
            _ => [state.Builder(value)]
        };
        var rules = row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => Declaration(property.Value));
        var validator = new FileValidator(rules, options =>
        {
            foreach (var name in new[] { "dimensions", "image", "required" }) options.Messages[name] = "validation." + name;
            if (row.TryGetProperty("customMessages", out var messages) && messages.ValueKind == JsonValueKind.Object) foreach (var message in messages.EnumerateObject()) options.Messages[message.Name] = message.Value.GetString()!;
            if (row.TryGetProperty("attributes", out var attributes) && attributes.ValueKind == JsonValueKind.Object) foreach (var attribute in attributes.EnumerateObject()) options.Attributes[attribute.Name] = attribute.Value.GetString()!;
        });
        Assert.Empty(state.Trace);
        var input = state.Native(row.GetProperty("input")) as Dictionary<string, object?> ?? [];
        if (row.TryGetProperty("runtimeError", out var runtimeError))
        {
            if (runtimeError.GetProperty("phase").GetString() == "prepare") Assert.Throws<InvalidOperationException>(() => validator.Validate(input));
            else Assert.Throws<ArgumentException>(() => validator.Validate(input));
        }
        else
        {
            var errors = validator.Validate(input);
            Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Native dimensions case {number}: {json}");
            Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), errors.All());
            NativeValidatedOutputTests.Compare(state.Native(row.GetProperty("errorMap")), errors.ToDictionary());
        }
        Assert.Equal(row.GetProperty("trace").EnumerateArray().Select(value => (value.GetProperty("id").GetString(), value.GetProperty("text").GetString())), state.Trace);
    }

    [Fact]
    public void MatchesEveryPinnedDimensionStringObservation()
    {
        using var fixture = Fixture();
        foreach (var row in fixture.RootElement.GetProperty("strings").EnumerateArray())
        {
            var state = new DecodeState(); Assert.Equal(row.GetProperty("expected").GetString(), state.Builder(row.GetProperty("rule")).ToString());
            Assert.Equal(row.GetProperty("trace").EnumerateArray().Select(value => (value.GetProperty("id").GetString(), value.GetProperty("text").GetString())), state.Trace);
        }
    }

    [Fact]
    public void PreparesAllWildcardParametersBeforeCallbacksAndRefreshesEachRun()
    {
        using var fixture = Fixture(); var bytes = Png(fixture);
        using var stream = new MemoryStream(bytes); var file = new FormFile(stream, 0, bytes.Length, "value", "image.png");
        var text = new MutableText { Value = "3" }; var rule = new DimensionsValidationRule().Width(text).Height(2); var expectedCalls = 2;
        Assert.Equal(0, text.Calls);
        var validator = new FileValidator(new Dictionary<string, object[]>
        {
            ["probe"] = [new JsonValidationRule(_ => { Assert.Equal(expectedCalls, text.Calls); text.Value = "4"; })],
            ["rows.*.value"] = [rule]
        });
        Assert.Equal(0, text.Calls);
        var input = new Dictionary<string, object?> { ["probe"] = true, ["rows"] = new[] { new Dictionary<string, object?> { ["value"] = file }, new Dictionary<string, object?> { ["value"] = file } } };
        var result = validator.Safe(input); Assert.Same(file, result.Input("rows.0.value")); Assert.Same(file, result.Input("rows.1.value")); Assert.Equal(2, text.Calls);
        expectedCalls = 4; Assert.Equal(2, validator.Validate(input).Count); Assert.Equal(4, text.Calls);
        Assert.Equal(0, stream.Position); Assert.True(stream.CanRead);
        rule.Width(3); expectedCalls = 4; Assert.Equal(0, validator.Validate(input).Count);
    }

    [Fact]
    public void FluentPoliciesDistinguishLiveObjectsFromCapturedDimensionDeclarations()
    {
        using var fixture = Fixture(); var bytes = Png(fixture);
        using var stream = new MemoryStream(bytes); var file = new FormFile(stream, 0, bytes.Length, "value", "image.png");
        var text = new MutableText { Value = "3" }; var rule = new DimensionsValidationRule().Width(text).Height(2);
        var captured = new FileValidationRule().Dimensions(rule); Assert.Equal(1, text.Calls);
        var live = new FileValidationRule().Rules(rule); text.Value = "4";
        Assert.True(captured.Passes(file)); Assert.Equal(1, text.Calls);
        Assert.False(live.Passes(file)); Assert.Equal(2, text.Calls);
        var validator = new FileValidator(new Dictionary<string, object[]> { ["image"] = [rule] }, options =>
        {
            options.Attributes["image"] = "Photo";
            options.Messages["dimensions"] = ":attribute :width :height";
            options.Replacers["dimensions"] = context => { Assert.Equal(new string?[] { "width=4", "height=2" }, context.Parameters); return context.Message; };
        });
        Assert.Equal("Photo :width :height", validator.Validate(new Dictionary<string, object?> { ["image"] = file }).First());
        var builtin = new FileValidator(new Dictionary<string, object[]> { ["image"] = [rule] }, options => options.Messages["dimensions"] = ":attribute :width :height");
        Assert.Equal("image 4 2", builtin.Validate(new Dictionary<string, object?> { ["image"] = file }).First());
        Assert.Equal(0, stream.Position); Assert.True(stream.CanRead);
    }

    internal static byte[] Png(JsonDocument fixture) => Convert.FromBase64String(fixture.RootElement.GetProperty("cases").EnumerateArray()
        .Select(row => row.GetProperty("input")).Where(input => input.ValueKind == JsonValueKind.Object && input.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$file", out _))
        .First().GetProperty("value").GetProperty("content").GetString()!);
    private sealed class MutableText
    {
        public string Value { get; set; } = ""; public int Calls { get; private set; }
        public override string ToString() { Calls++; return Value; }
    }

    private sealed class DecodeState
    {
        private readonly Dictionary<string, object> texts = [];
        public List<(string? Id, string? Text)> Trace { get; } = [];
        public DimensionsValidationRule Builder(JsonElement descriptor)
        {
            var constraints = descriptor.GetProperty("$dimensions");
            return new DimensionsValidationRule(constraints.ValueKind == JsonValueKind.Array ? [] : constraints.EnumerateObject().ToDictionary(property => property.Name, property => Native(property.Value)));
        }
        public object? Native(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Object)
            {
                if (value.TryGetProperty("$dimensionText", out var text))
                {
                    var id = value.GetProperty("id").GetString()!;
                    if (!texts.TryGetValue(id, out var instance)) texts[id] = instance = new ObservedText(text.GetString()!, value.GetProperty("toggle").GetBoolean(), rendered => Trace.Add((id, rendered)));
                    return instance;
                }
                if (value.TryGetProperty("$file", out _))
                {
                    var bytes = Convert.FromBase64String(value.GetProperty("content").GetString()!);
                    return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "value", value.GetProperty("name").GetString()!);
                }
                if (value.TryGetProperty("$dimensionEnum", out _)) return DimensionEnum.Invalid;
                if (!value.EnumerateObject().Any(property => property.Name.StartsWith('$'))) return value.EnumerateObject().ToDictionary(property => property.Name, property => Native(property.Value));
            }
            if (value.ValueKind == JsonValueKind.Array) return value.EnumerateArray().Select(Native).ToArray();
            return FilePresenceValidationTests.Native(value);
        }
    }
    private sealed class ObservedText(string text, bool toggle, Action<string> observe)
    {
        public override string ToString() { var result = text; observe(result); if (toggle) text = result == "3" ? "4" : "3"; return result; }
    }
}
