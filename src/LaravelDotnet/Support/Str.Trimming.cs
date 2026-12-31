using System.Text;

namespace LaravelDotnet.Support;

public static partial class Str
{
    private const string PhpAsciiTrimCharacters = " \n\r\t\v\0";
    public static string Trim(string value, string? characters = null) => TrimString(value, characters, true, true);
    public static string Ltrim(string value, string? characters = null) => TrimString(value, characters, true, false);
    public static string Rtrim(string value, string? characters = null) => TrimString(value, characters, false, true);
    public static byte[] TrimUtf8(ReadOnlySpan<byte> value) => TrimDefaultUtf8(value, true, true);
    public static byte[] LtrimUtf8(ReadOnlySpan<byte> value) => TrimDefaultUtf8(value, true, false);
    public static byte[] RtrimUtf8(ReadOnlySpan<byte> value) => TrimDefaultUtf8(value, false, true);
    public static byte[] TrimUtf8(ReadOnlySpan<byte> value, ReadOnlySpan<byte> characters) => TrimByteEdges(value, characters, true, true);
    public static byte[] LtrimUtf8(ReadOnlySpan<byte> value, ReadOnlySpan<byte> characters) => TrimByteEdges(value, characters, true, false);
    public static byte[] RtrimUtf8(ReadOnlySpan<byte> value, ReadOnlySpan<byte> characters) => TrimByteEdges(value, characters, false, true);

    private static string TrimString(string value, string? characters, bool leading, bool trailing)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (characters is not null) return StrictUtf8.GetString(TrimByteEdges(StrictUtf8.GetBytes(value), StrictUtf8.GetBytes(characters), leading, trailing));
        if (IsValidReplacementText(value)) return TrimUnicodeEdges(value, leading, trailing);
        var text = value.AsSpan();
        if (leading) text = text.TrimStart(PhpAsciiTrimCharacters);
        if (trailing) text = text.TrimEnd(PhpAsciiTrimCharacters);
        return text.ToString();
    }
    private static byte[] TrimDefaultUtf8(ReadOnlySpan<byte> value, bool leading, bool trailing)
    {
        try { return StrictUtf8.GetBytes(TrimUnicodeEdges(StrictUtf8.GetString(value), leading, trailing)); }
        catch (DecoderFallbackException) { return TrimByteEdges(value, " \n\r\t\v\0"u8, leading, trailing); }
    }
    private static byte[] TrimByteEdges(ReadOnlySpan<byte> value, ReadOnlySpan<byte> characters, bool leading, bool trailing, bool rejectMalformed = true)
    {
        Span<bool> mask = stackalloc bool[256];
        PhpByteCharacterSet.Fill(characters, mask, rejectMalformed);
        var first = 0;
        var end = value.Length;
        if (leading) while (first < end && mask[value[first]]) first++;
        if (trailing) while (end > first && mask[value[end - 1]]) end--;
        return value[first..end].ToArray();
    }
    private static string TrimUnicodeEdges(string value, bool leading, bool trailing)
    {
        var text = value.AsSpan();
        if (leading)
            while (!text.IsEmpty)
            {
                Rune.DecodeFromUtf16(text, out var rune, out var size);
                if (!IsTrimCharacter(rune)) break;
                text = text[size..];
            }
        if (trailing)
            while (!text.IsEmpty)
            {
                Rune.DecodeLastFromUtf16(text, out var rune, out var size);
                if (!IsTrimCharacter(rune)) break;
                text = text[..^size];
            }
        return text.Length == value.Length ? value : text.ToString();
    }
}
