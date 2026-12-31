using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private sealed record DistinctValue(string Key, JsonElement Value, object? Plain)
    {
        private bool folded;
        private string? caseFold;
        public string? CaseFold
        {
            get
            {
                if (!folded) { folded = true; if (UnicodeSimpleCaseFold.TryFold(ScalarText(Value), out var text)) caseFold = text; }
                return caseFold;
            }
        }
    }

    private static bool DistinctPasses(Segment[] scope, string key, JsonElement value, JsonElement root, string[] options,
        Dictionary<string, List<DistinctValue>> cache)
    {
        var identity = JsonSerializer.Serialize(scope);
        if (!cache.TryGetValue(identity, out var candidates))
            cache[identity] = candidates = CollectDistinctValues(scope, root);
        var folded = "";
        var ignoreCase = options.Contains("ignore_case", StringComparer.Ordinal) && value.ValueKind == JsonValueKind.String
            && UnicodeSimpleCaseFold.TryFold(value.GetString()!, out folded);
        var strict = options.Contains("strict", StringComparer.Ordinal);
        var plain = JsonData.ConvertJson(value);
        foreach (var other in candidates)
        {
            if (other.Key == key) continue;
            var equal = ignoreCase ? other.CaseFold is { } candidate && UnicodeSimpleCaseFold.MatchesFolded(folded, candidate)
                : strict ? StrictlyEqual(value, other.Value) : Arr.ValuesEqual(plain, other.Plain, strict: false);
            if (equal) return false;
        }
        return true;
    }

    private static List<DistinctValue> CollectDistinctValues(Segment[] segments, JsonElement root)
    {
        var result = new List<DistinctValue>();
        var path = new string[segments.Length];
        void Collect(int depth, JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Undefined) return;
            if (depth == segments.Length)
            {
                if (value.ValueKind is JsonValueKind.Array or JsonValueKind.Object && Entries(value).Any()) return;
                result.Add(new(string.Join('.', path), value, JsonData.ConvertJson(value)));
                return;
            }
            var segment = segments[depth];
            if (!segment.Wildcard)
            {
                path[depth] = segment.Name;
                Collect(depth + 1, Child(value, segment.Name));
            }
            else if (value.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
                foreach (var (name, child) in Entries(value))
                {
                    path[depth] = name;
                    Collect(depth + 1, child);
                }
        }
        Collect(0, root);
        return result;
    }

}
