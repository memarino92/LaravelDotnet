using System.Globalization;
using System.Text.Json;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private static string? CompareFields(Check check, Field field, string[] path, JsonElement value, JsonElement root)
    {
        const string mismatch = "confirmation does not match.";
        if (check.Kind == Rule.Confirmed && check.Others is null)
        {
            var parent = root;
            foreach (var segment in path.AsSpan(0, path.Length - 1)) parent = Child(parent, segment);
            return StrictlyEqual(value, Child(parent, path[^1] + "_confirmation")) ? null : mismatch;
        }
        string? firstName = null;
        foreach (var other in check.Others!)
        {
            var resolved = new string[other.Length];
            var wildcard = 0;
            var candidate = root;
            for (var i = 0; i < other.Length; i++)
            {
                var key = other[i].Name;
                if (other[i].Wildcard)
                {
                    while (wildcard < field.Path.Length && !field.Path[wildcard].Wildcard) wildcard++;
                    if (wildcard < path.Length) key = path[wildcard++];
                }
                resolved[i] = key;
                candidate = Child(candidate, key);
            }
            firstName ??= string.Join('.', resolved).Replace('_', ' ');
            var equal = StrictlyEqual(value, candidate);
            if (check.Kind == Rule.Confirmed) return equal ? null : mismatch;
            if (check.Kind == Rule.Same) return equal ? null : $"must match {firstName}.";
            if (candidate.ValueKind != JsonValueKind.Undefined && equal) return $"and {firstName} must be different.";
        }
        return null;
    }

    private static bool StrictlyEqual(JsonElement left, JsonElement right)
    {
        if (left.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
        {
            if (right.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object)) return false;
            using var a = Entries(left).GetEnumerator();
            using var b = Entries(right).GetEnumerator();
            while (a.MoveNext())
                if (!b.MoveNext() || a.Current.Key != b.Current.Key || !StrictlyEqual(a.Current.Value, b.Current.Value))
                    return false;
            return !b.MoveNext();
        }
        if (left.ValueKind == JsonValueKind.Null && right.ValueKind == JsonValueKind.Undefined) return true;
        if (left.ValueKind != right.ValueKind) return false;
        if (left.ValueKind == JsonValueKind.Number)
        {
            var integer = left.TryGetInt64(out var a);
            if (integer != right.TryGetInt64(out var b)) return false;
            return integer ? a == b : left.GetDouble() == right.GetDouble();
        }
        return left.ValueKind != JsonValueKind.String || left.GetString() == right.GetString();
    }

    private static IEnumerable<KeyValuePair<string, JsonElement>> Entries(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array)
            return value.EnumerateArray().Select((item, i) =>
                KeyValuePair.Create(i.ToString(CultureInfo.InvariantCulture), item));
        var properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject()) properties[property.Name] = property.Value;
        return properties;
    }
}
