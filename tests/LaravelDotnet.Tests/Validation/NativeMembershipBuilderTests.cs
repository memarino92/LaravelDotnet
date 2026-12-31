using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeMembershipBuilderTests
{
    private enum StringStatus { [JsonStringEnumMemberName("pending")] pending, [JsonStringEnumMemberName("done")] done }
    private enum IntegerStatus { pending = 1, done = 2 }
    private enum PureEnum { [JsonStringEnumMemberName("one")] one, [JsonStringEnumMemberName("two")] two }

    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-membership-builders.json")));
        var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MatchesPinnedNativeMembershipBuilders(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var state = new DecodeState(row.GetProperty("trace").EnumerateArray().Select(value => value.Clone()).ToArray());
        object[] Declaration(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString()!.Split('|').Cast<object>().ToArray(),
            JsonValueKind.Array => value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? (object)item.GetString()! : state.Builder(item)).ToArray(),
            _ => [state.Builder(value)]
        };
        var rules = row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => Declaration(property.Value));
        var native = state.Native(row.GetProperty("input")); var input = native is Dictionary<string, object?> map ? map : new Dictionary<string, object?>();
        var validator = new FileValidator(rules, options =>
        { foreach (var property in row.GetProperty("templates").EnumerateObject()) options.Messages[property.Name] = property.Value.GetString()!; });
        Assert.Equal(0, state.Cursor);
        if (row.TryGetProperty("runtimeError", out _)) Assert.Throws<InvalidOperationException>(() => validator.Validate(input));
        else
        {
            var errors = validator.Validate(input);
            Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Reference case {number}: {json}");
            Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), errors.All());
            NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(row.GetProperty("errorMap")), errors.ToDictionary());
        }
        Assert.Equal(state.TraceLength, state.Cursor);
    }

    [Fact]
    public void MatchesPinnedMembershipStringRepresentations()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-membership-builders.json")));
        foreach (var row in fixture.RootElement.GetProperty("strings").EnumerateArray()) Assert.Equal(row.GetProperty("expected").GetString(), new DecodeState([]).Builder(row.GetProperty("rule")).ToString());
    }

    [Fact]
    public void CapturesContainersButDefersStringConversionUntilEachPreparation()
    {
        var text = new MutableText { Text = "foo" }; var choices = new List<object?> { text };
        var rule = new InRule(choices); choices.Add("extra"); Assert.Equal(0, text.Calls);
        var validator = new FileValidator(new Dictionary<string, object[]> { ["value"] = [rule] }); Assert.Equal(0, text.Calls);
        text.Text = "bar";
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["value"] = "bar" }).Count); Assert.Equal(1, text.Calls);
        text.Text = "baz";
        Assert.Equal(1, validator.Validate(new Dictionary<string, object?> { ["value"] = "bar" }).Count); Assert.Equal(2, text.Calls);
        Assert.Equal(1, validator.Validate(new Dictionary<string, object?> { ["value"] = "extra" }).Count);
    }

    [Fact]
    public void PreparesEveryWildcardBeforeFieldValidationAndKeepsPipesInsideChoices()
    {
        var text = new MutableText { Text = "foo|bar" };
        var validator = new FileValidator(new Dictionary<string, object[]>
        {
            ["probe"] = [new JsonValidationRule(_ => { Assert.Equal(2, text.Calls); text.Text = "changed"; })],
            ["rows.*.value"] = [new InRule(text)]
        });
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["probe"] = "present", ["rows"] = new[] { new Dictionary<string, object?> { ["value"] = "foo|bar" }, new() { ["value"] = "foo|bar" } } }).Count);
        var deny = new FileValidator(new Dictionary<string, object[]> { ["value"] = [new NotInRule("foo|bar")] });
        Assert.Equal(1, deny.Validate(new Dictionary<string, object?> { ["value"] = "foo|bar" }).Count);
    }

    [Fact]
    public void BuilderMessagesAndReplacersRetainCompleteChoiceParameters()
    {
        var validator = new FileValidator(new Dictionary<string, object[]> { ["choice"] = [new InRule("red|blue", "a,b")] }, options =>
        {
            options.Messages["in"] = ":attribute allows :values.";
            options.Replacers["in"] = context => { Assert.Equal(new[] { "red|blue", "a,b" }, context.Parameters); return context.Message.Replace(":values", string.Join(", ", context.Parameters), StringComparison.Ordinal); };
        });
        Assert.Equal("choice allows red|blue, a,b.", validator.Validate(new Dictionary<string, object?> { ["choice"] = "other" }).First());
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["choice"] = "red|blue" }).Count);
        var defaults = new FileValidator(new Dictionary<string, object[]> { ["choice"] = [new InRule("red|blue", "a,b")] }, options => options.Messages["in"] = ":attribute allows :values.");
        Assert.Equal("choice allows red|blue, a,b.", defaults.Validate(new Dictionary<string, object?> { ["choice"] = "other" }).First());
    }

    private sealed class MutableText
    {
        public string Text { get; set; } = ""; public int Calls { get; private set; }
        public override string ToString() { Calls++; return Text; }
    }

    private sealed class ObservedText(Func<string> text)
    { public override string ToString() => text(); }

    private sealed class DecodeState(JsonElement[] trace)
    {
        private readonly Dictionary<string, object> texts = new();
        public int Cursor { get; private set; }
        public int TraceLength => trace.Length;
        public object Builder(JsonElement value)
        {
            var source = value.GetProperty("values");
            var values = source.ValueKind == JsonValueKind.Array ? source.EnumerateArray().Select(Native).ToArray() : source.EnumerateObject().Select(property => Native(property.Value)).ToArray();
            return value.GetProperty("$membership").GetString() == "in" ? new InRule((object)values) : new NotInRule((object)values);
        }
        public object? Native(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$choiceText", out _))
            {
                var id = value.GetProperty("id").GetString()!;
                if (!texts.TryGetValue(id, out var text)) texts[id] = text = new ObservedText(() =>
                {
                    Assert.True(Cursor < trace.Length, "Unexpected membership parameter conversion"); var expected = trace[Cursor++]; Assert.Equal(id, expected.GetProperty("id").GetString()); return expected.GetProperty("text").GetString()!;
                });
                return text;
            }
            if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$enum", out var type))
            {
                var name = value.GetProperty("case").GetString()!;
                return type.GetString() switch { "StringStatus" => Enum.Parse<StringStatus>(name), "IntegerStatus" => Enum.Parse<IntegerStatus>(name), "PureEnum" => Enum.Parse<PureEnum>(name), _ => throw new InvalidDataException("Unknown enum") };
            }
            if (value.ValueKind == JsonValueKind.Array) return value.EnumerateArray().Select(Native).ToArray();
            if (value.ValueKind == JsonValueKind.Object && !value.EnumerateObject().Any(property => property.Name.StartsWith('$')))
                return value.EnumerateObject().ToDictionary(property => property.Name, property => Native(property.Value));
            return FilePresenceValidationTests.Native(value);
        }
    }
}
