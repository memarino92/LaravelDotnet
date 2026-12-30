using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    private sealed record ReferenceMembership(Segment[] Prefix, string Pattern, string Display)
    {
        public static ReferenceMembership Parse(string reference)
        {
            var wildcard = reference.Length;
            for (var index = 0; index < reference.Length; index++)
            {
                if (reference[index] == '\\' && index + 1 < reference.Length) { index++; continue; }
                if (reference[index] == '*') { wildcard = index; break; }
            }
            var leading = reference[..wildcard];
            while (leading.EndsWith('.'))
            {
                var slashes = 0;
                for (var index = leading.Length - 2; index >= 0 && leading[index] == '\\'; index--) slashes++;
                if (slashes % 2 != 0) break;
                leading = leading[..^1];
            }
            return new(leading.Length == 0 ? [] : ParsePath(leading), EncodePattern(reference),
                string.Join('.', ParsePath(reference).Select(segment => segment.Name)).Replace('_', ' '));
        }

        public bool Passes(JsonElement value, JsonElement root)
        {
            var source = root;
            foreach (var segment in Prefix) source = Child(source, segment.Name);
            if (source.ValueKind == JsonValueKind.Undefined) return false;
            var prefix = string.Join('.', Prefix.Select(segment => EncodeKey(segment.Name)));
            return Leaves(source, prefix, Prefix.Length > 0).Any(candidate => Str.Is(Pattern, candidate.Key)
                && StrictlyEqual(value, candidate.Value));
        }

        private static IEnumerable<KeyValuePair<string, JsonElement>> Leaves(JsonElement value, string key, bool hasPrefix)
        {
            if (value.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
            {
                var children = Entries(value).ToArray();
                if (children.Length > 0)
                {
                    foreach (var (name, child) in children)
                        foreach (var leaf in Leaves(child, hasPrefix ? key + "." + EncodeKey(name) : EncodeKey(name), true))
                            yield return leaf;
                    yield break;
                }
            }
            yield return KeyValuePair.Create(key, value);
        }

        private static string EncodeKey(string value) => value.Replace("%", "%25").Replace(".", "%2E").Replace("*", "%2A").Replace("\\", "%5C");

        private static string EncodePattern(string pattern)
        {
            var result = new StringBuilder(pattern.Length);
            for (var index = 0; index < pattern.Length; index++)
            {
                var symbol = pattern[index];
                if (symbol == '\\' && index + 1 < pattern.Length && pattern[index + 1] is '.' or '*' or '\\')
                    result.Append(EncodeKey(pattern[++index].ToString()));
                else if (symbol is '.' or '*') result.Append(symbol);
                else result.Append(EncodeKey(symbol.ToString()));
            }
            return result.ToString();
        }
    }
}
