using System.Globalization;
using System.Text.Json;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private static string? CompareFields(Check check, Field field, string[] path, JsonElement value, JsonElement root, ValidationMessages messages)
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
            var (candidate, name) = ResolveOther(other, field, path, root, messages);
            firstName ??= name;
            var equal = StrictlyEqual(value, candidate);
            if (check.Kind == Rule.Confirmed) return equal ? null : mismatch;
            if (check.Kind == Rule.Same) return equal ? null : $"must match {firstName}.";
            if (candidate.ValueKind != JsonValueKind.Undefined && equal) return $"and {firstName} must be different.";
        }
        return null;
    }

    private static (JsonElement Value, string Name) ResolveOther(Segment[] other, Field field, string[] path, JsonElement root, ValidationMessages messages)
    {
        var resolved = ResolveOtherPath(other, field, path);
        var candidate = root;
        foreach (var key in resolved) candidate = Child(candidate, key);
        return (candidate, messages.Display(resolved));
    }

    private static string[] ResolveOtherPath(Segment[] other, Field field, string[] path)
    {
        var resolved = new string[other.Length];
        var wildcard = 0;
        for (var i = 0; i < other.Length; i++)
        {
            var key = other[i].Name;
            if (other[i].Wildcard)
            {
                while (wildcard < field.Path.Length && !field.Path[wildcard].Wildcard) wildcard++;
                if (wildcard < path.Length) key = path[wildcard++];
            }
            resolved[i] = key;
        }
        return resolved;
    }

    private static string? ConsentError(Check check, Field field, string[] path, JsonElement root, ValidationMessages messages)
    {
        var (value, name) = ResolveOther(check.Others![0], field, path, root, messages);
        var accepted = check.Kind is Rule.RequiredIfAccepted or Rule.ProhibitedIfAccepted;
        if (Acceptance(value) != accepted) return null;
        var restriction = check.Kind is Rule.RequiredIfAccepted or Rule.RequiredIfDeclined ? "required" : "prohibited";
        return $"is {restriction} when {name} is {(accepted ? "accepted" : "declined")}.";
    }

    private static string? ConditionalFieldError(Check check, Field field, string[] path, JsonElement root, ValidationMessages messages)
    {
        var others = check.Others!;
        var present = 0;
        var keysOnly = check.Kind is Rule.PresentWith or Rule.PresentWithAll or Rule.MissingWith or Rule.MissingWithAll;
        var names = new string[others.Length];
        for (var i = 0; i < others.Length; i++)
        {
            var (value, name) = ResolveOther(others[i], field, path, root, messages);
            names[i] = name;
            if (keysOnly ? value.ValueKind != JsonValueKind.Undefined : !IsEmpty(value, IsBlank(value))) present++;
        }
        var list = string.Join(" / ", names);
        return check.Kind switch
        {
            Rule.RequiredWith when present > 0 => $"is required when {list} is present.",
            Rule.Prohibits when present > 0 => $"prohibits {list} from being present.",
            Rule.RequiredWithAll when present == others.Length => $"is required when {list} are present.",
            Rule.RequiredWithout when present < others.Length => $"is required when {list} is not present.",
            Rule.RequiredWithoutAll when present == 0 => $"is required when none of {list} are present.",
            Rule.PresentWith when present > 0 => $"must be present when {list} is present.",
            Rule.PresentWithAll when present == others.Length => $"must be present when {list} are present.",
            Rule.MissingWith when present > 0 => $"must be missing when {list} is present.",
            Rule.MissingWithAll when present == others.Length => $"must be missing when {list} are present.",
            _ => null
        };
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
