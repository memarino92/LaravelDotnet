using System.Text.Json;
using System.Text.Json.Serialization;
using LaravelDotnet.Validation;
using LaravelDotnet.Support;
using Xunit;

namespace LaravelDotnet.Tests.Validation;

public sealed class NativeEnumValidationTests
{
    public enum StringStatus { [JsonStringEnumMemberName("pending")] pending, [JsonStringEnumMemberName("done")] done }
    public enum IntegerStatus { pending = 1, done = 2 }
    public enum PureEnum { one, two }
    public enum NumericStringStatus { [JsonStringEnumMemberName("0")] zero, [JsonStringEnumMemberName("1")] one, [JsonStringEnumMemberName("1.5")] fraction, [JsonStringEnumMemberName("1.0E+20")] big, [JsonStringEnumMemberName("INF")] infinity, [JsonStringEnumMemberName("NAN")] not_a_number, [JsonStringEnumMemberName("-9223372036854775808")] minimum }
    public enum IntegerZeroStatus { zero, one }

    public static IEnumerable<object[]> ReferenceCases()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-enums.json")));
        var number = 0;
        foreach (var row in fixture.RootElement.GetProperty("cases").EnumerateArray()) yield return [++number, row.GetRawText()];
    }
    [Theory]
    [MemberData(nameof(ReferenceCases))]
    public void MatchesPinnedLaravelNativeEnums(int number, string json)
    {
        using var document = JsonDocument.Parse(json); var row = document.RootElement;
        var input = row.GetProperty("input").ValueKind == JsonValueKind.Array ? new Dictionary<string, object?>() : (Dictionary<string, object?>)Native(row.GetProperty("input"))!;
        var rules = row.GetProperty("rules").EnumerateObject().ToDictionary(property => property.Name, property => Declarations(property.Value));
        var validator = new FileValidator(rules, options =>
        {
            foreach (var property in row.GetProperty("templates").EnumerateObject()) options.Messages[property.Name] = property.Value.GetString()!;
            if (row.TryGetProperty("customMessages", out var messages)) foreach (var property in messages.EnumerateObject()) options.Messages[property.Name] = property.Value.GetString()!;
            if (row.TryGetProperty("attributes", out var attributes)) foreach (var property in attributes.EnumerateObject()) options.Attributes[property.Name] = property.Value.GetString()!;
        });
        var errors = validator.Validate(input);
        Assert.True(row.GetProperty("valid").GetBoolean() == (errors.Count == 0), $"Reference case {number}: {json}");
        Assert.Equal(row.GetProperty("messages").EnumerateArray().Select(value => value.GetString()), errors.All());
        NativeValidatedOutputTests.Compare(FilePresenceValidationTests.Native(row.GetProperty("errorMap")), errors.ToDictionary());
    }

    [Fact]
    public void MatchesPinnedEnumStringRepresentations()
    {
        using var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "native-enums.json")));
        foreach (var row in fixture.RootElement.GetProperty("strings").EnumerateArray()) Assert.Equal(row.GetProperty("expected").GetString(), Builder(row.GetProperty("rule")).ToString());
    }

    [Fact]
    public void NativeBuildersSnapshotRestrictionsAndPreserveTypedValues()
    {
        var rule = new EnumValidationRule<StringStatus>().Only(StringStatus.done);
        var validator = new FileValidator(new Dictionary<string, object[]> { ["status"] = [rule] });
        rule.Only(StringStatus.pending);
        var input = new Dictionary<string, object?> { ["status"] = StringStatus.done };
        var selected = validator.Safe(input);
        Assert.Same(input["status"], selected.Input("status")); Assert.Equal(StringStatus.done, Assert.IsType<StringStatus>(selected.Input("status")));
        Assert.Equal("The selected status is invalid.", validator.Validate(new Dictionary<string, object?> { ["status"] = StringStatus.pending }).First());
        var integer = new FileValidator(new Dictionary<string, object[]> { ["status"] = [new EnumValidationRule<IntegerStatus>()] });
        Assert.Equal(1, integer.Validate(new Dictionary<string, object?> { ["status"] = StringStatus.done }).Count);
    }

    [Fact]
    public void RegisteredCallbacksUseNativeEnumsAndKeepJsonValidationWorking()
    {
        var callback = new EnumValidationRule<StringStatus>().Only(StringStatus.done).ToJsonRule();
        var native = new FileValidator(new Dictionary<string, string> { ["status"] = "state" }, options => options.CustomRules["state"] = callback);
        Assert.Equal(0, native.Validate(new Dictionary<string, object?> { ["status"] = StringStatus.done }).Count);
        Assert.Equal(1, native.Validate(new Dictionary<string, object?> { ["status"] = IntegerStatus.done }).Count);
        var json = new JsonValidator(new Dictionary<string, string> { ["status"] = "state" }, options => options.CustomRules["state"] = callback);
        Assert.Equal(0, json.Validate(JsonSerializer.SerializeToElement(new { status = "done" })).Count);
    }

    [Fact]
    public void PureEnumModeAndArrayableRestrictionsAreSnapshotted()
    {
        var pure = new EnumValidationRule<PureEnum>().InstancesOnly();
        var validator = new FileValidator(new Dictionary<string, object[]> { ["status"] = [pure] });
        pure.InstancesOnly(false);
        Assert.Equal(0, validator.Validate(new Dictionary<string, object?> { ["status"] = PureEnum.one }).Count);
        Assert.Equal(1, validator.Validate(new Dictionary<string, object?> { ["status"] = 0 }).Count);
        var restrictions = new Collection(new object[] { StringStatus.done });
        var rule = new EnumValidationRule<StringStatus>().Only(restrictions);
        Assert.True(rule.Passes(StringStatus.done)); Assert.False(rule.Passes(StringStatus.pending));
        var except = new EnumValidationRule<StringStatus>().Except(restrictions);
        Assert.False(except.Passes(StringStatus.done)); Assert.True(except.Passes(StringStatus.pending));
        Assert.Equal("in:\"one\",\"two\"", new EnumValidationRule<PureEnum>().InstancesOnly().ToString());
    }

    [Fact]
    public void WeakBooleanAndFloatEnumConversionsMatchAcrossNativeAndJsonCallbacks()
    {
        var zero = new EnumValidationRule<NumericStringStatus>().Only(NumericStringStatus.zero);
        Assert.True(zero.Passes(false));
        var one = new EnumValidationRule<NumericStringStatus>().Only(NumericStringStatus.one);
        Assert.True(one.Passes(1.5)); Assert.False(new EnumValidationRule<NumericStringStatus>().Only(NumericStringStatus.fraction).Passes(1.5));
        var json = new JsonValidator(new Dictionary<string, string> { ["status"] = "enum_value" }, options => options.CustomRules["enum_value"] = one.ToJsonRule());
        Assert.Equal(0, json.Validate(JsonSerializer.SerializeToElement(new { status = 1.5 })).Count);
    }

    private static object[] Declarations(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Array => value.EnumerateArray().Select(item => item.ValueKind == JsonValueKind.String ? (object)item.GetString()! : Builder(item)).ToArray(),
        JsonValueKind.String => value.GetString()!.Split('|').Cast<object>().ToArray(),
        _ => [Builder(value)]
    };

    private static object Builder(JsonElement value) => value.GetProperty("$enumRule").GetString() switch
    {
        "StringStatus" => Rule<StringStatus>(value), "IntegerStatus" => Rule<IntegerStatus>(value), "PureEnum" => Rule<PureEnum>(value).InstancesOnly(),
        "NumericStringStatus" => Rule<NumericStringStatus>(value), "IntegerZeroStatus" => Rule<IntegerZeroStatus>(value), _ => throw new InvalidDataException("Unknown reference enum")
    };

    private static EnumValidationRule<T> Rule<T>(JsonElement value) where T : struct, Enum => LaravelDotnet.Validation.Rule.Enum<T>()
        .Only(value.GetProperty("only").EnumerateArray().Select(item => Enum.Parse<T>(item.GetString()!)))
        .Except(value.GetProperty("except").EnumerateArray().Select(item => Enum.Parse<T>(item.GetString()!)));

    private static object? Native(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$enum", out var type))
        {
            var name = value.GetProperty("case").GetString()!;
            return type.GetString() switch { "StringStatus" => Enum.Parse<StringStatus>(name), "IntegerStatus" => Enum.Parse<IntegerStatus>(name), "PureEnum" => Enum.Parse<PureEnum>(name), _ => throw new InvalidDataException("Unknown enum value") };
        }
        if (value.ValueKind == JsonValueKind.Object && !value.EnumerateObject().Any(property => property.Name.StartsWith('$')))
            return value.EnumerateObject().ToDictionary(property => property.Name, property => Native(property.Value));
        if (value.ValueKind == JsonValueKind.Array) return value.EnumerateArray().Select(Native).ToArray();
        return FilePresenceValidationTests.Native(value);
    }
}
