using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using LaravelDotnet.Support;

namespace LaravelDotnet.ConsoleSupport;

/// <summary>Console display measurements and human-readable progress values.</summary>
public static class ConsoleHelper
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly Regex Sgr = new("\u001b\\[[^m]*m", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    private static readonly Regex Links = new("\u001b]8;[^;]*;[^\u001b]*\u001b\\\\", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    public static int Length(string? text) => ConsoleFormatter.HelperLength(text ?? "");
    public static int Width(string? text) => ConsoleFormatter.HelperWidth(text ?? "");
    public static string Substring(string? text, int from, int? length = null)
    {
        text ??= "";
        if (text.All(character => character < 128 && character != '\r'))
        {
            var (start, count) = Range(text.Length, from, length); return text.Substring(start, count);
        }
        var elements = new List<string>(); var iterator = StringInfo.GetTextElementEnumerator(text.Normalize(NormalizationForm.FormC));
        while(iterator.MoveNext()) elements.Add(iterator.GetTextElement());
        var (offset, size) = Range(elements.Count, from, length); return string.Concat(elements.Skip(offset).Take(size));
    }
    private static (int Start, int Count) Range(int total, int from, int? length)
    {
        var start = (int)Math.Clamp(from < 0 ? (long)total + from : from, 0, total);
        var count = length is null ? total - start : length < 0 ? Math.Max(0L, (long)total + length.Value - start) : Math.Min(length.Value, total - start);
        return (start, (int)count);
    }
    public static string SubstringToWidth(string? text, int width)
    {
        var prefix = Substring(text, 0, width);
        if(width <= 0 || Width(prefix) <= width) return prefix;
        var low = 0; var high = width - 1;
        while(low < high) { var length = (int)(((long)low + high + 1) / 2); if(Width(Substring(text, 0, length)) <= width) low = length; else high = length - 1; }
        return Substring(text, 0, low);
    }
    public static int Length(ReadOnlySpan<byte> bytes, Encoding? legacyEncoding = null)
    {
        if(TryDecode(bytes, Utf8, out var text)) return Length(text);
        return legacyEncoding is not null && TryDecode(bytes, legacyEncoding, out text) ? text.EnumerateRunes().Count() : bytes.Length;
    }
    public static int Width(ReadOnlySpan<byte> bytes, Encoding? legacyEncoding = null)
    {
        if(TryDecode(bytes, Utf8, out var text)) return Width(text);
        return legacyEncoding is not null && TryDecode(bytes, legacyEncoding, out text) ? checked((int)UnicodeTextWidth.Measure(text)) : bytes.Length;
    }
    public static byte[] Substring(ReadOnlySpan<byte> bytes, int from, int? length = null, Encoding? legacyEncoding = null)
    {
        if(TryDecode(bytes, Utf8, out var text)) return Utf8.GetBytes(Substring(text, from, length));
        if(legacyEncoding is not null && TryDecode(bytes, legacyEncoding, out text))
        {
            var runes = text.EnumerateRunes().Select(rune => rune.ToString()).ToArray(); var (start, count) = Range(runes.Length, from, length);
            return legacyEncoding.GetBytes(string.Concat(runes.Skip(start).Take(count)));
        }
        var (offset, size) = Range(bytes.Length, from, length); return bytes.Slice(offset, size).ToArray();
    }
    private static bool TryDecode(ReadOnlySpan<byte> bytes, Encoding encoding, out string text)
    {
        var strict = (Encoding)encoding.Clone(); strict.DecoderFallback = DecoderFallback.ExceptionFallback;
        try { text = strict.GetString(bytes); return true; } catch(DecoderFallbackException) { text = ""; return false; }
    }
    public static string FormatTime(double seconds, int precision = 1)
    {
        var milliseconds = PhpInteger(seconds * 1000); if(milliseconds == 0) return "< 1 ms";
        long[] units = [1, 1000, 60000, 3600000, 86400000]; string[] labels = ["ms", "s", "min", "h", "d"];
        var parts = new SortedDictionary<int, string>();
        for(var index = 0; index < units.Length; index++)
        {
            var remainder = index + 1 < units.Length ? milliseconds % units[index + 1] : milliseconds;
            var removal = (long)index - precision; if(removal is >= int.MinValue and <= int.MaxValue) parts.Remove((int)removal);
            if(remainder == 0) continue;
            parts[index] = DataString.Read((double)remainder / units[index], strict: false) + " " + labels[index];
            if(milliseconds == remainder) break;
            milliseconds -= remainder;
        }
        return string.Join(", ", parts.Reverse().Select(pair => pair.Value));
    }
    private static long PhpInteger(double value)
    {
        if(!double.IsFinite(value)) return 0;
        var integer = new System.Numerics.BigInteger(Math.Truncate(value)); var modulus = System.Numerics.BigInteger.One << 64;
        integer = (integer % modulus + modulus) % modulus; if(integer >= (System.Numerics.BigInteger.One << 63)) integer -= modulus;
        return (long)integer;
    }
    public static string FormatMemory(long memory)
    {
        if(memory < 0 && memory != long.MinValue) return "-" + FormatMemory(-memory);
        if(memory >= 1073741824) return (memory / 1024d / 1024 / 1024).ToString("F1", CultureInfo.InvariantCulture) + " GiB";
        if(memory >= 1048576) return (memory / 1024d / 1024).ToString("F1", CultureInfo.InvariantCulture) + " MiB";
        if(memory >= 1024) return (memory / 1024).ToString(CultureInfo.InvariantCulture) + " KiB";
        return memory.ToString(CultureInfo.InvariantCulture) + " B";
    }
    public static string RemoveDecoration(ConsoleFormatter formatter, string? text)
    {
        ArgumentNullException.ThrowIfNull(formatter); text ??= "";
        if(!text.Contains('<') && !text.Contains('\u001b') && !text.Contains("\\>", StringComparison.Ordinal) && !text.Contains('\0')) return text;
        var decorated = formatter.Decorated; formatter.Decorated = false;
        try { return StripAnsi(formatter.Format(text)); }
        finally { formatter.Decorated = decorated; }
    }
    internal static string StripAnsi(string text) => Links.Replace(Sgr.Replace(text, ""), "");
}
