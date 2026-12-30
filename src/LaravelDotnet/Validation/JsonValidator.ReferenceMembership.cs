using System.Text;
using System.Text.Json;
using LaravelDotnet.Support;

namespace LaravelDotnet.Validation;

public sealed partial class JsonValidator
{
    internal static bool NativeReferenceMembership(object? value, object? root, string reference) => ReferenceMembership.Parse(reference).PassesNative(value, root);
    private sealed record ReferenceMembership(Segment[] Prefix, string Pattern, Segment[] Path)
    {
        public static ReferenceMembership Parse(string reference)
        {
            // Unlike dependent field rules, Laravel does not unescape in_array parameters.
            var wildcard = reference.IndexOf('*');
            var leading = (wildcard < 0 ? reference : reference[..wildcard]).TrimEnd('.');
            static Segment[] Segments(string path) => path.Split('.').Select(part => new Segment(part, part == "*")).ToArray();
            return new(leading.Length == 0 ? [] : Segments(leading), EncodePattern(reference), Segments(reference));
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

        public bool PassesNative(object? value, object? root)
        {
            if (!TryReadNativeValue(root, Prefix.Select(segment => segment.Name).ToArray(), out var source)) return false;
            var prefix = string.Join('.', Prefix.Select(segment => EncodeKey(segment.Name)));
            return NativeLeaves(source, prefix, Prefix.Length > 0).Any(candidate => Str.Is(Pattern, candidate.Key) && FilePolicy.StrictNativeEqual(value, candidate.Value));
        }

        private static IEnumerable<KeyValuePair<string, object?>> NativeLeaves(object? value, string key, bool hasPrefix)
        {
            value = FilePolicy.NativePlain(value);
            if (Arr.Accessible(value))
            {
                var children = Arr.Entries(value!).ToArray();
                if (children.Length > 0)
                {
                    foreach (var (name, child) in children)
                        foreach (var leaf in NativeLeaves(child, hasPrefix ? key + "." + EncodeKey(name) : EncodeKey(name), true)) yield return leaf;
                    yield break;
                }
            }
            yield return KeyValuePair.Create(key, value);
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
                if (symbol is '.' or '*') result.Append(symbol);
                else result.Append(EncodeKey(symbol.ToString()));
            }
            return result.ToString();
        }
    }
}
