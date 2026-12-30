using System.Text.Json;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private static string? CompareSizes(Check check, Field field, string[] path, JsonElement value, ValidationRun run)
    {
        var valueNumeric = IsNumeric(value, strict: false);
        if (valueNumeric) run.NumericComparisons.Add(check.Kind);
        var keys = ResolveOtherPath(check.Others![0], field, path);
        var other = run.Root;
        foreach (var key in keys) other = Child(other, key);
        var name = string.Join('.', keys);
        var numericParameter = !check.Keys![0].Contains('\\') && NumericString().IsMatch(name);
        var numeric = run.IsNumeric(field);
        var literal = other.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined && valueNumeric && numericParameter;
        var comparable = literal || !numericParameter && (numeric && valueNumeric && IsNumeric(other, strict: false) || SameSizeType(value, other));
        if (comparable)
        {
            var first = SizeLimit.Measure(numeric, value);
            var second = literal ? DecimalSize.Parse(name, constrainExponent: false) : SizeLimit.Measure(numeric, other);
            if (first is not null && second is not null)
            {
                var comparison = first.CompareTo(second);
                if (check.Kind switch { Rule.Gt => comparison > 0, Rule.Gte => comparison >= 0, Rule.Lt => comparison < 0, _ => comparison <= 0 }) return null;
            }
        }
        var display = run.Messages.Display(keys);
        if (field.Array && !numeric)
            return check.Kind switch
            {
                Rule.Gt => $"must have more than {display} items.",
                Rule.Gte => $"must have {display} items or more.",
                Rule.Lt => $"must have less than {display} items.",
                _ => $"must not have more than {display} items."
            };
        var relation = check.Kind switch
        {
            Rule.Gt => "greater than", Rule.Gte => "greater than or equal to",
            Rule.Lt => "less than", _ => "less than or equal to"
        };
        return $"must be {relation} {display}{(numeric ? "" : " characters")}.";
    }

    private static bool SameSizeType(JsonElement first, JsonElement second)
    {
        static int Type(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.Undefined or JsonValueKind.Null => 0,
            JsonValueKind.True or JsonValueKind.False => 1,
            JsonValueKind.String => 2,
            JsonValueKind.Number => value.TryGetInt64(out _) ? 3 : 4,
            _ => 5
        };
        return Type(first) == Type(second);
    }
}
