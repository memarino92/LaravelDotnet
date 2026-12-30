using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private sealed record ValueCondition(Segment[] Other, string?[] Values);

    private static string? ValueConditionError(Check check, Field field, string[] path, JsonElement value, ValidationRun run)
    {
        var condition = check.Condition!;
        var keys = ResolveOtherPath(condition.Other, field, path);
        var other = run.Root;
        foreach (var key in keys) other = Child(other, key);
        if (check.Kind == Rule.RequiredIf && other.ValueKind == JsonValueKind.Undefined) return null;
        var matches = ConditionMatches(condition, keys, other, run);
        var unless = check.Kind is Rule.RequiredUnless or Rule.ProhibitedUnless or Rule.PresentUnless or Rule.MissingUnless;
        if (matches == unless) return null;
        var empty = IsEmpty(value, IsBlank(value));
        var invalid = check.Kind switch
        {
            Rule.RequiredIf or Rule.RequiredUnless => empty,
            Rule.ProhibitedIf or Rule.ProhibitedUnless => !empty,
            Rule.PresentIf or Rule.PresentUnless => value.ValueKind == JsonValueKind.Undefined,
            Rule.MissingIf or Rule.MissingUnless => value.ValueKind != JsonValueKind.Undefined,
            Rule.AcceptedIf => Acceptance(value) != true,
            Rule.DeclinedIf => Acceptance(value) != false,
            _ => false
        };
        if (!invalid) return null;
        var name = run.Messages.Display(keys);
        var plain = JsonData.ConvertJson(other);
        var display = run.Messages.Value(keys, unless ? condition.Values[0] : plain);
        var verb = check.Kind switch
        {
            Rule.RequiredIf or Rule.RequiredUnless => "is required",
            Rule.ProhibitedIf or Rule.ProhibitedUnless => "is prohibited",
            Rule.PresentIf or Rule.PresentUnless => "must be present",
            Rule.MissingIf or Rule.MissingUnless => "must be missing",
            Rule.AcceptedIf => "must be accepted",
            _ => "must be declined"
        };
        if (check.Kind is Rule.RequiredUnless or Rule.ProhibitedUnless)
            return $"{verb} unless {name} is in {string.Join(", ", condition.Values.Select(candidate => run.Messages.Value(keys, candidate)))}.";
        return $"{verb} {(unless ? "unless" : "when")} {name} is {display}.";
    }

    private static bool ConditionMatches(ValueCondition condition, string[] keys, JsonElement other, ValidationRun run)
    {
        var boolean = other.ValueKind is JsonValueKind.True or JsonValueKind.False || HasBooleanRule(keys, run);
        var isNull = other.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined;
        var plain = JsonData.ConvertJson(other);
        return condition.Values.Any(expected =>
        {
            object? candidate = boolean && expected is "true" or "false" ? expected == "true" : expected;
            if (isNull && candidate is string text && text.Equals("null", StringComparison.OrdinalIgnoreCase)) candidate = null;
            return Arr.ValuesEqual(plain, candidate, strict: isNull || other.ValueKind is JsonValueKind.True or JsonValueKind.False);
        });
    }
    private static bool HasBooleanRule(string[] keys, ValidationRun run) =>
        !run.RemovedRules.Contains(JsonSerializer.Serialize(keys)) && run.Fields.Any(candidate => candidate.ConvertsBoolean
            && candidate.Path.Length == keys.Length && candidate.Path.Select((segment, index) => segment.Wildcard || segment.Name == keys[index]).All(match => match));

    private static string DisplayConditionValue(object? value) => value switch
    {
        null => "empty", true => "true", false => "false",
        System.Collections.IDictionary or System.Collections.IList => "array",
        double number => PhpNumber.FloatText(number),
        _ => Str.StringValue(value)
    };
}
