using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Support;
using LaravelDotnet.Validation;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class ArrayValidationRuleTests
{
    private enum ArrayKeys { [JsonStringEnumMemberName("key_1")] key_1, [JsonStringEnumMemberName("key_2")] key_2, [JsonStringEnumMemberName("key_3")] key_3 }
    private enum ArrayKeysBacked { [JsonStringEnumMemberName("key_1")] key_1, [JsonStringEnumMemberName("key_2")] key_2, [JsonStringEnumMemberName("key_3")] key_3 }
    private static JsonDocument Fixture() => JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "array-builder.json")));
    public static IEnumerable<object[]> ReferenceCases() => Cases("cases");
    public static IEnumerable<object[]> OutputCases() => Cases("outputs");
    private static IEnumerable<object[]> Cases(string property)
    {
        using var fixture = Fixture(); var index = 0;
        foreach (var row in fixture.RootElement.GetProperty(property).EnumerateArray()) yield return [++index, row.GetRawText()];
    }

    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MatchesPinnedArrayBuilderValidation(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var validator = Validator(row);
        var input = Input(row);
        if (row.TryGetProperty("runtimeError", out _)) { Assert.Throws<InvalidOperationException>(() => validator.Validate(input)); return; }
        var errors = validator.Validate(input);
        Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Array builder case {number}: {json}");
        Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), errors.All());
        NativeValidatedOutputTests.Compare(Native(row.GetProperty("errorMap")), errors.ToDictionary());
    }

    [Theory]
    [MemberData(nameof(OutputCases))]
    public void MatchesPinnedArrayBuilderValidatedOutput(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var validator = Validator(row); var input = Input(row); var prune = row.GetProperty("prune").GetBoolean();
        if (row.TryGetProperty("errors", out var errors))
        {
            var exception = Assert.Throws<ValidationException>(() => validator.Validated(input, prune));
            NativeValidatedOutputTests.Compare(Native(errors), exception.Errors.ToDictionary(), $"Array output case {number}");
        }
        else NativeValidatedOutputTests.Compare(Native(row.GetProperty("expected")), validator.Validated(input, prune), $"Array output case {number}");
    }

    private static Dictionary<string, object?> Input(JsonElement row) => Native(row.GetProperty("input")) as Dictionary<string, object?> ?? [];
    private static FileValidator Validator(JsonElement row)
    {
        object[] Declaration(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString()!.Split('|').Cast<object>().ToArray(),
            JsonValueKind.Array => value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? (object)item.GetString()! : Builder(item)).ToArray(),
            _ => [Builder(value)]
        };
        return new FileValidator(row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => Declaration(property.Value)), options =>
        {
            foreach (var name in new[] { "array", "file", "required" }) options.Messages[name] = "validation." + name;
            foreach (var name in new[] { "min", "max", "between", "size" }) foreach (var type in new[] { "numeric", "string", "file", "array" }) options.Messages[name + "." + type] = "validation." + name + "." + type;
        });
    }

    [Fact]
    public void MatchesEveryPinnedArrayStringObservation()
    {
        using var fixture = Fixture();
        foreach (var row in fixture.RootElement.GetProperty("strings").EnumerateArray()) Assert.Equal(row.GetProperty("expected").GetString(), Builder(row.GetProperty("rule")).ToString());
    }

    private static ArrayValidationRule Builder(JsonElement descriptor)
    {
        var source = descriptor.GetProperty("keys");
        var keys = source.ValueKind == JsonValueKind.Array ? source.EnumerateArray().Select(Native).ToArray() : source.EnumerateObject().Select(property => Native(property.Value)).ToArray();
        var rule = new ArrayValidationRule((object)keys);
        foreach (var constraint in descriptor.GetProperty("constraints").EnumerateArray())
        {
            var parts = constraint.GetString()!.Split(':'); var values = parts[1].Split(',').Select(value => int.Parse(value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            _ = parts[0] switch { "min" => rule.Min(values[0]), "max" => rule.Max(values[0]), "size" => rule.Exactly(values[0]), "between" => rule.Between(values[0], values[1]), _ => throw new InvalidDataException("Unknown array constraint.") };
        }
        return rule;
    }

    private static object? Native(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$keyEnum", out var type)) return type.GetString() == "ArrayKeys" ? (object)Enum.Parse<ArrayKeys>(value.GetProperty("case").GetString()!) : Enum.Parse<ArrayKeysBacked>(value.GetProperty("case").GetString()!);
        if (value.ValueKind == JsonValueKind.Array) return value.EnumerateArray().Select(Native).ToArray();
        if (value.ValueKind == JsonValueKind.Object && !value.EnumerateObject().Any(property => property.Name.StartsWith('$'))) return value.EnumerateObject().ToDictionary(property => property.Name, property => Native(property.Value));
        return FilePresenceValidationTests.Native(value);
    }

    [Fact]
    public void SnapshotsContainersAndRendersKeysWhenTheValidatorIsConstructed()
    {
        var text = new MutableText { Value = "photo" }; var keys = new List<object?> { text };
        var rule = new ArrayValidationRule(new KeyCollection(keys)).Min(1); keys.Add("extra");
        Assert.Equal("array:photo|min:1", rule.ToString()); text.Value = "copy";
        var validator = new FileValidator(new Dictionary<string, object[]> { ["value"] = [rule] });
        rule.Max(0); text.Value = "changed";
        using var stream = new MemoryStream([1, 2, 3]); var file = new Microsoft.AspNetCore.Http.FormFile(stream, 0, 3, "copy", "copy.txt");
        var input = new Dictionary<string, object?> { ["value"] = new Dictionary<string, object?> { ["copy"] = file } };
        Assert.Same(file, Assert.IsType<Dictionary<string, object?>>(validator.Safe(input, excludeUnvalidatedArrayKeys: true).Input("value"))["copy"]);
        Assert.False(new FileValidationRule().Rules(rule).Passes(file));
        Assert.Throws<ArgumentNullException>(() => new ArrayValidationRule(null!));
    }

    private sealed class KeyCollection(List<object?> keys) : IArrayable { public object ToArrayValue() => keys; }
    private sealed class MutableText { public string Value { get; set; } = ""; public override string ToString() => Value; }
}
