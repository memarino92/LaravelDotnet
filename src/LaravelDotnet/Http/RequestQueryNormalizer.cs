using System.Globalization;
using System.Text;
using LaravelDotnet.Support;

namespace LaravelDotnet.Http;

// Symfony HttpFoundation query normalization. See LICENSE.symfony.md.
internal static class RequestQueryNormalizer
{
    private static string Decode(string value) => Encoding.Latin1.GetString(UriQueryCodec.Decode(Encoding.UTF8.GetBytes(value.Replace('+', ' '))));
    private static string Encode(string value)
    {
        var output = new StringBuilder();
        foreach (var item in Encoding.Latin1.GetBytes(value))
            if (item is >= (byte)'a' and <= (byte)'z' or >= (byte)'A' and <= (byte)'Z' or >= (byte)'0' and <= (byte)'9' or (byte)'-' or (byte)'_' or (byte)'.' or (byte)'~') output.Append((char)item);
            else output.Append('%').Append(item.ToString("X2", CultureInfo.InvariantCulture));
        return output.ToString();
    }
    private static List<KeyValuePair<string, string>> Pairs(string query)
    {
        var pairs = new List<KeyValuePair<string, string>>();
        foreach (var raw in query.Split('&'))
        {
            var pair = raw.Split('\0')[0]; var equals = pair.IndexOf('=');
            var name = Decode(equals < 0 ? pair : pair[..equals]).Split('\0')[0].TrimStart(' ');
            var value = equals < 0 ? "" : Decode(pair[(equals + 1)..]);
            if (raw.Length > 0) pairs.Add(KeyValuePair.Create(name, value));
        }
        return pairs;
    }
    internal static PhpValueArray ParseInput(string query)
    {
        var parsed = RequestUrlExtensions.ParseFields(Pairs(query).Take(1000).Select(pair => KeyValuePair.Create(pair.Key, Encoding.Latin1.GetBytes(pair.Value))), preserveDots: false);
        return ConvertMap(parsed);
        static PhpValueArray ConvertMap(Dictionary<string, object?> source)
        {
            var result = new PhpValueArray();
            foreach (var (key, value) in source)
                result[Encoding.Latin1.GetBytes(key)] = value is Dictionary<string, object?> nested ? ConvertMap(nested) : value;
            return result;
        }
    }
    internal static string Normalize(string query)
    {
        var pairs = Pairs(query);
        var encoded = pairs.Select(pair =>
        {
            var bracket = pair.Key.IndexOf('['); var root = bracket < 0 ? pair.Key : pair.Key[..bracket];
            if (root.Length == 0) return KeyValuePair.Create("", pair.Value);
            var name = Convert.ToHexString(Encoding.Latin1.GetBytes(root)) + (bracket < 0 ? "" : pair.Key[bracket..]);
            if (bracket >= 0 && name.Contains('[') && !name.Contains(']')) name = name.Replace('[', '_').Replace(' ', '_').Replace('.', '_');
            return KeyValuePair.Create(name, pair.Value);
        }).Take(1000);
        var parsed = RequestUrlExtensions.ParseFields(encoded, preserveDots: false);
        var restored = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in parsed)
        {
            var split = key.IndexOf('_'); var root = split < 0 ? key : key[..split];
            var name = Encoding.Latin1.GetString(Convert.FromHexString(root)) + (split < 0 ? "" : "[" + key[(split + 1)..]);
            restored[name] = value;
        }
        var names = restored.Keys.Select(name => name.Replace('.', '_').Replace(' ', '_').Replace('[', '_')).ToArray();
        if (names.Distinct(StringComparer.Ordinal).Count() != names.Length)
            return string.Join("&", pairs.Select(pair => Encode(pair.Key) + "=" + Encode(pair.Value)));
        var parts = new List<string>();
        foreach (var (key, value) in restored.OrderBy(entry => entry.Key, RequestUrlExtensions.QueryKeyOrder)) Add(key, value);
        return string.Join("&", parts);
        void Add(string prefix, object? value)
        {
            if (value is Dictionary<string, object?> nested)
            { foreach (var (key, item) in nested) Add(prefix + "[" + key + "]", item); }
            else parts.Add(Encode(prefix) + "=" + Encode((string)value!));
        }
    }
}
