using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private sealed record DistinctValue(string Key, JsonElement Value, object? Plain);

    private static bool DistinctPasses(Segment[] scope, string key, JsonElement value, JsonElement root, string[] options,
        Dictionary<string, List<DistinctValue>> cache)
    {
        var identity = JsonSerializer.Serialize(scope);
        if (!cache.TryGetValue(identity, out var candidates))
            cache[identity] = candidates = CollectDistinctValues(scope, root);
        var ignoreCase = options.Contains("ignore_case", StringComparer.Ordinal) && value.ValueKind == JsonValueKind.String;
        var strict = options.Contains("strict", StringComparer.Ordinal);
        var plain = JsonData.ConvertJson(value);
        var pattern = ignoreCase ? new Regex("^" + Regex.Escape(FoldSupplementary(value.GetString()!)) + "$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1)) : null;
        foreach (var other in candidates)
        {
            if (other.Key == key) continue;
            var equal = pattern is not null ? pattern.IsMatch(FoldSupplementary(ScalarText(other.Value)))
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

    private static string FoldSupplementary(string text)
    {
        if (!text.Any(char.IsSurrogate)) return text;
        var folded = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes()) folded.Append((rune.IsBmp ? rune : Rune.ToLowerInvariant(rune)).ToString());
        return folded.ToString();
    }
}
