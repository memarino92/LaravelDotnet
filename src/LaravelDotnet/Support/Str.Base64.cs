using System.Text;

namespace LaravelDotnet.Support;

public static partial class Str
{
    public static string ToBase64(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Convert.ToBase64String(StrictUtf8.GetBytes(value));
    }
    public static string ToBase64(ReadOnlySpan<byte> value) => Convert.ToBase64String(value);

    public static byte[]? FromBase64(string value, bool strict = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        using var output = new MemoryStream();
        var padding = 0;
        var digits = 0;
        var bits = 0;
        var pending = 0;
        foreach (var character in value)
        {
            if (character == '=') { padding++; continue; }
            var digit = character switch
            {
                >= 'A' and <= 'Z' => character - 'A', >= 'a' and <= 'z' => character - 'a' + 26,
                >= '0' and <= '9' => character - '0' + 52, '+' => 62, '/' => 63, _ => -1
            };
            if (digit < 0)
            {
                if (strict && character is not (' ' or '\t' or '\r' or '\n')) return null;
                continue;
            }
            if (strict && padding > 0) return null;
            pending = (pending << 6) | digit;
            bits += 6;
            digits++;
            if (bits >= 8)
            {
                bits -= 8;
                output.WriteByte((byte)(pending >> bits));
                pending &= (1 << bits) - 1;
            }
        }
        if (strict && (digits % 4 == 1 || padding > 0 && (padding > 2 || (digits + padding) % 4 != 0))) return null;
        return output.ToArray();
    }

    public static byte[]? FromBase64(ReadOnlySpan<byte> value, bool strict = false) => FromBase64(Encoding.Latin1.GetString(value), strict);
}
