using System.Globalization;
using System.Text;
using System.Collections;

namespace LaravelDotnet.Support;

// League URI's unmangled PHP query extraction rules. See LICENSE.uri.md.
internal static class UriQueryCodec
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static int Hex(byte value) => value switch { >= (byte)'0' and <= (byte)'9' => value - '0', >= (byte)'a' and <= (byte)'f' => value - 'a' + 10, >= (byte)'A' and <= (byte)'F' => value - 'A' + 10, _ => -1 };
    internal static byte[] Decode(ReadOnlySpan<byte> value)
    {
        using var output = new MemoryStream();
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] == '%' && index + 2 < value.Length && Hex(value[index + 1]) is var high && high >= 0 && Hex(value[index + 2]) is var low && low >= 0)
            {
                output.WriteByte((byte)(high * 16 + low)); index += 2;
            }
            else output.WriteByte(value[index]);
        }
        return output.ToArray();
    }
    internal static PhpValueArray Parse(string query)
    {
        var result = new PhpValueArray();
        foreach (var pair in query.Split('&'))
        {
            var equals = pair.IndexOf('=');
            var name = Decode(Encoding.ASCII.GetBytes(equals < 0 ? pair : pair[..equals]));
            var value = equals < 0 ? [] : Decode(Encoding.ASCII.GetBytes(pair[(equals + 1)..]));
            var target = result;
            while (name.Length > 0)
            {
                var left = name.AsSpan().IndexOf((byte)'[');
                var right = left < 0 ? -1 : name.AsSpan(left).IndexOf((byte)']');
                if (left < 0 || right < 0) { target[name] = value; break; }
                right += left;
                var key = left == 0 ? "0"u8.ToArray() : name[..left];
                if (!target.TryGetValue(key, out var existing) || existing is not PhpValueArray) target[key] = existing = new PhpValueArray();
                target = (PhpValueArray)existing;
                var remaining = name[(right + 1)..];
                if (remaining.Length == 0 || remaining[0] != '[' || !remaining.Contains((byte)']')) remaining = [];
                var inside = name[(left + 1)..right];
                name = [.. inside, .. remaining];
                if (name.Length == 0) { target.Append(value); break; }
            }
        }
        return result;
    }
    internal static Dictionary<string, object?> TextArray(PhpValueArray value)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, item) in value)
        {
            var name = key switch { string text => text, long integer => integer.ToString(CultureInfo.InvariantCulture), byte[] bytes => Utf8.GetString(bytes), _ => throw new InvalidOperationException("Unexpected PHP query key.") };
            result[name] = TextValue(item);
        }
        return result;
    }
    internal static object? TextValue(object? value) => value switch { PhpValueArray nested => TextArray(nested), byte[] bytes => TextOrBytes(bytes), _ => value };
    private static object TextOrBytes(byte[] bytes) { try { return Utf8.GetString(bytes); } catch (DecoderFallbackException) { return (byte[])bytes.Clone(); } }
    internal static byte[] Bytes(object key) => key switch { byte[] bytes => bytes, string text => Utf8.GetBytes(text), _ => Encoding.ASCII.GetBytes(Convert.ToString(key, CultureInfo.InvariantCulture)!) };
    internal static PhpValueArray Array(object source)
    {
        var ancestors = new HashSet<object>(ReferenceEqualityComparer.Instance);
        return (PhpValueArray)ConvertValue(source)!;
        object? ConvertValue(object? value)
        {
            if (value is IArrayable arrayable) value = arrayable.ToArrayValue();
            if (value is not IEnumerable || value is string or byte[]) return value;
            if (!ancestors.Add(value)) throw new ArgumentException("Cannot encode a cyclic collection.", nameof(source));
            IEnumerable<KeyValuePair<object, object?>> entries = value switch
            {
                PhpValueArray php => php,
                IDictionary<string, object?> map => map.Select(entry => new KeyValuePair<object, object?>(entry.Key, entry.Value)),
                IDictionary map => map.Cast<DictionaryEntry>().Select(entry => new KeyValuePair<object, object?>(entry.Key, entry.Value)),
                IEnumerable sequence => sequence.Cast<object?>().Select((item, index) => new KeyValuePair<object, object?>((long)index, item)),
                _ => throw new InvalidOperationException()
            };
            var result = new PhpValueArray();
            foreach (var (key, item) in entries) result[key] = ConvertValue(item);
            ancestors.Remove(value); return result;
        }
    }
    private static byte[][] Segments(object key) => Encoding.Latin1.GetString(Bytes(key)).Split('.').Select(Encoding.Latin1.GetBytes).ToArray();
    internal static void Set(PhpValueArray target, object key, object? value)
    {
        var segments = Segments(key);
        foreach (var segment in segments[..^1])
        {
            if (!target.TryGetValue(segment, out var child) || child is not PhpValueArray) target[segment] = child = new PhpValueArray();
            target = (PhpValueArray)child;
        }
        target[segments[^1]] = value;
    }
    internal static bool Has(PhpValueArray target, object key)
    {
        if (target.ContainsKey(key)) return true;
        object? current = target;
        foreach (var segment in Segments(key)) if (current is not PhpValueArray array || !array.TryGetValue(segment, out current)) return false;
        return true;
    }
    internal static void Forget(PhpValueArray target, object key)
    {
        if (target.Remove(key)) return;
        var segments = Segments(key);
        foreach (var segment in segments[..^1])
        {
            if (!target.TryGetValue(segment, out var child) || child is not PhpValueArray array) return;
            target = array;
        }
        target.Remove(segments[^1]);
    }
}
