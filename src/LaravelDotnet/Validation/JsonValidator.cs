using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

/// <summary>Validates JSON fields against Laravel pipe-delimited rules.</summary>
public sealed partial class JsonValidator
{
    private enum Rule
    {
        Required, Present, Filled, String, Boolean, BooleanStrict, Array, Sometimes, Nullable, Bail,
        Integer, IntegerStrict, Numeric, NumericStrict
    }
    private sealed record Segment(string Name, bool Wildcard);
    private sealed record Field(Segment[] Path, Rule[] Rules);
    private readonly Field[] fields;

    public JsonValidator(IReadOnlyDictionary<string, string> rules)
    {
        fields = rules.Select(pair => new Field(
            Regex.Split(pair.Key, @"(?<!\\)\.").Select(key =>
                new Segment(key.Replace(@"\.", ".").Replace(@"\*", "*"), key == "*")).ToArray(),
            pair.Value.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(ParseRule).ToArray())).ToArray();
    }

    public MessageBag Validate(JsonElement input)
    {
        if (input.ValueKind is not (JsonValueKind.Object or JsonValueKind.Array))
            throw new ArgumentException("Validation input must be a JSON object or array.", nameof(input));
        var errors = new MessageBag();
        foreach (var field in fields)
            Visit(field, 0, null, input, errors);
        return errors;
    }

    private static Rule ParseRule(string token) => token.ToLowerInvariant() switch
    {
        "required" => Rule.Required, "present" => Rule.Present, "filled" => Rule.Filled,
        "string" => Rule.String, "bool" or "boolean" => Rule.Boolean,
        "bool:strict" or "boolean:strict" => Rule.BooleanStrict, "array" => Rule.Array,
        "sometimes" => Rule.Sometimes, "nullable" => Rule.Nullable, "bail" => Rule.Bail,
        "int" or "integer" => Rule.Integer, "int:strict" or "integer:strict" => Rule.IntegerStrict,
        "numeric" => Rule.Numeric, "numeric:strict" => Rule.NumericStrict,
        _ => throw new ArgumentException($"Unsupported Laravel validation rule [{token}].")
    };

    private static void Visit(Field field, int depth, string? prefix, JsonElement value, MessageBag errors)
    {
        if (depth == field.Path.Length)
        {
            ValidateField(field.Rules, prefix!, value, errors);
            return;
        }

        var segment = field.Path[depth];
        string Path(string key) => prefix is null ? key : prefix + "." + key;
        if (!segment.Wildcard)
        {
            Visit(field, depth + 1, Path(segment.Name), Child(value, segment.Name), errors);
        }
        else if (value.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var item in value.EnumerateArray())
                Visit(field, depth + 1, Path((index++).ToString(CultureInfo.InvariantCulture)), item, errors);
        }
        else if (value.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in value.EnumerateObject())
                Visit(field, depth + 1, Path(property.Name), property.Value, errors);
        }
    }

    private static JsonElement Child(JsonElement parent, string key)
    {
        if (parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(key, out var child))
            return child;
        if (parent.ValueKind == JsonValueKind.Array && int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
            && index < parent.GetArrayLength() && key == index.ToString(CultureInfo.InvariantCulture))
            return parent[index];
        return default;
    }

    private static void ValidateField(Rule[] rules, string key, JsonElement value, MessageBag errors)
    {
        var kind = value.ValueKind;
        var missing = kind == JsonValueKind.Undefined;
        if (missing && rules.Contains(Rule.Sometimes))
            return;
        var blank = kind == JsonValueKind.String && value.GetString()!.AsSpan().Trim(" \t\n\r\0\v").IsEmpty;
        var nullable = kind == JsonValueKind.Null && rules.Contains(Rule.Nullable);
        foreach (var rule in rules)
        {
            var implicitRule = rule is Rule.Required or Rule.Filled or Rule.Present;
            if (!implicitRule && (missing || blank || nullable))
                continue;
            var error = rule switch
            {
                Rule.Present when missing => "must be present.",
                Rule.Required when IsEmpty(value, blank) => "is required.",
                Rule.Filled when !missing && IsEmpty(value, blank) => "must have a value.",
                Rule.String when kind != JsonValueKind.String => "must be a string.",
                Rule.Array when kind is not (JsonValueKind.Array or JsonValueKind.Object) => "must be an array.",
                Rule.Boolean or Rule.BooleanStrict when !IsBoolean(value, rule == Rule.BooleanStrict) => "must be true or false.",
                Rule.Integer or Rule.IntegerStrict when !IsInteger(value, rule == Rule.IntegerStrict) => "must be an integer.",
                Rule.Numeric or Rule.NumericStrict when !IsNumeric(value, rule == Rule.NumericStrict) => "must be a number.",
                _ => null
            };
            if (error is null)
                continue;
            errors.Add(key, $"The {key.Replace('_', ' ')} field {error}");
            if (implicitRule || rules.Contains(Rule.Bail))
                break;
        }
    }

    private static bool IsEmpty(JsonElement value, bool blank) => value.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => true,
        JsonValueKind.Array => value.GetArrayLength() == 0,
        JsonValueKind.Object => !value.EnumerateObject().Any(),
        _ => blank
    };

    private static bool IsBoolean(JsonElement value, bool strict) => value.ValueKind switch
    {
        JsonValueKind.True or JsonValueKind.False => true,
        JsonValueKind.Number when !strict => value.TryGetInt64(out var integer) && integer is 0 or 1,
        JsonValueKind.String when !strict => value.GetString() is "0" or "1",
        _ => false
    };
}
