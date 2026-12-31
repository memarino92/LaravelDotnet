using System.Text.Json;
using LaravelDotnet.Support;
using Microsoft.AspNetCore.Http;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private sealed record NativeDistinctValue(string Key, object? Value)
    {
        private bool folded;
        private string? caseFold;
        public bool Matches(string pattern)
        {
            if (Value is not null && Value is not string && Value is not bool && Value is not char && !NativeNumeric(Value, strict: true))
                return NativeDistinctText(Value) is { } text && UnicodeSimpleCaseFold.MatchesFoldedLiteral(pattern, text);
            if (!folded)
            {
                folded = true;
                if (NativeDistinctText(Value) is { } text && UnicodeSimpleCaseFold.TryFold(text, out var result)) caseFold = result;
            }
            return caseFold is not null && UnicodeSimpleCaseFold.MatchesFolded(pattern, caseFold);
        }
    }
    private static bool NativeDistinctPasses(Segment[] scope, string key, object? value, object? root, string[] options,
        Dictionary<string, List<NativeDistinctValue>> cache)
    {
        var identity = JsonSerializer.Serialize(scope);
        if (!cache.TryGetValue(identity, out var candidates)) cache[identity] = candidates = CollectNativeDistinctValues(scope, root);
        value = FilePolicy.NativePlain(value);
        var folded = "";
        var ignoreCase = options.Contains("ignore_case", StringComparer.Ordinal) && value is string text && UnicodeSimpleCaseFold.TryFold(text, out folded);
        var strict = options.Contains("strict", StringComparer.Ordinal);
        foreach (var other in candidates)
        {
            if (other.Key == key) continue;
            var equal = ignoreCase ? other.Matches(folded)
                : strict ? FilePolicy.StrictNativeEqual(value, other.Value) : NativeDistinctLooseEqual(value, other.Value);
            if (equal) return false;
        }
        return true;
    }
    private static string? NativeDistinctText(object? value)
    {
        if (value is IFormFile) return null; // Native uploads have no Symfony server-path cast.
        if (Arr.Accessible(value)) return "Array";
        if (value is null) return "";
        if (value is bool flag) return flag ? "1" : "";
        if (value is string or char || NativeNumeric(value, strict: true) || !value.GetType().IsValueType)
            return DataString.Read(value, strict: true) ?? throw new InvalidOperationException("Distinct ignore_case cannot convert a nonstringable object.");
        throw new InvalidOperationException("Distinct ignore_case cannot convert a nonstringable object.");
    }
    private static bool NativeDistinctLooseEqual(object? left, object? right)
    {
        if (left is null or bool || right is null or bool) return Arr.ValuesEqual(left, right, strict: false);
        if (left is IFormFile || right is IFormFile) return Equals(left, right);
        if (left is string && right is not null && right is not string && !right.GetType().IsValueType && !Arr.Accessible(right) && right is not IFormFile)
            right = DataString.Read(right, strict: true) ?? right;
        else if (right is string && left is not null && left is not string && !left.GetType().IsValueType && !Arr.Accessible(left) && left is not IFormFile)
            left = DataString.Read(left, strict: true) ?? left;
        if (Arr.Accessible(left) || Arr.Accessible(right))
        {
            if (!Arr.Accessible(left) || !Arr.Accessible(right)) return false;
            var leftEntries = Arr.Entries(left!).ToArray(); var rightEntries = Arr.Entries(right!).ToArray();
            return leftEntries.Length == rightEntries.Length && leftEntries.All(entry => Arr.TryKey(right, entry.Key, out var value) && NativeDistinctLooseEqual(entry.Value, value));
        }
        if (!(left is string or char || NativeNumeric(left, strict: true)) || !(right is string or char || NativeNumeric(right, strict: true))) return Equals(left, right);
        if (left is string text && (right is double number && double.IsInfinity(number) || right is float single && float.IsInfinity(single)))
            return text == DataString.Read(right, strict: true) || Arr.ValuesEqual(left, right, strict: false);
        if (right is string other && (left is double first && double.IsInfinity(first) || left is float second && float.IsInfinity(second)))
            return other == DataString.Read(left, strict: true) || Arr.ValuesEqual(left, right, strict: false);
        return Arr.ValuesEqual(left, right, strict: false);
    }
    private static List<NativeDistinctValue> CollectNativeDistinctValues(Segment[] scope, object? root)
    {
        var values = new List<NativeDistinctValue>(); var path = new string[scope.Length];
        void Collect(int depth, object? current)
        {
            current = FilePolicy.NativePlain(current);
            if (depth == scope.Length)
            {
                if (!Arr.Accessible(current) || !Arr.Entries(current!).Any()) values.Add(new(string.Join('.', path), current));
                return;
            }
            var segment = scope[depth];
            if (!segment.Wildcard)
            {
                path[depth] = segment.Name;
                if (Arr.TryKey(current, segment.Name, out var child)) Collect(depth + 1, child);
            }
            else if (Arr.Accessible(current)) foreach (var (name, child) in Arr.Entries(current!))
            { path[depth] = name; Collect(depth + 1, child); }
        }
        Collect(0, root); return values;
    }
}
