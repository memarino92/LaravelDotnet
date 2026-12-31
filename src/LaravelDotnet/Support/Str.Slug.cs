using System.Collections;
using System.Text;

namespace LaravelDotnet.Support;

public static partial class Str
{
    public static string Slug(string? value, string separator = "-", string? language = "en", object? dictionary = null) =>
        StrictUtf8.GetString(SlugUtf8(StrictUtf8.GetBytes(value ?? ""), StrictUtf8.GetBytes(separator), language, dictionary));
    public static byte[] SlugUtf8(ReadOnlySpan<byte> value, string separator = "-", string? language = "en", object? dictionary = null) =>
        SlugUtf8(value, StrictUtf8.GetBytes(separator), language, dictionary);
    public static byte[] SlugUtf8(ReadOnlySpan<byte> value, ReadOnlySpan<byte> separator, string? language = "en", object? dictionary = null)
    {
        if (dictionary is not null and not IEnumerable and not IArrayable) throw new ArgumentException("A slug dictionary must be iterable.", nameof(dictionary));
        if (dictionary is string or byte[]) throw new ArgumentException("A slug dictionary must be iterable entries.", nameof(dictionary));
        var entries = dictionary is null ? [new KeyValuePair<string, object?>("@", "at")] : Arr.IterableEntries(dictionary).ToArray();
        var replacements = entries.Select(entry => (Search: StrictUtf8.GetBytes(entry.Key), Replacement: RegexValueBytes(entry.Value))).ToArray();
        var title = language is null or "" or "0" ? value.ToArray() : AsciiUtf8(value, language);
        title = PhpRegex.Replace(separator.SequenceEqual("-"u8) ? "![_]+!u" : "![\\-]+!u", title, separator, null, -1) ?? [];
        foreach (var (search, replacement) in replacements)
        {
            using var buffer = new MemoryStream();
            buffer.Write(separator); buffer.Write(replacement); buffer.Write(separator);
            title = ReplaceUtf8(search, buffer.ToArray(), title);
        }
        string quoted;
        try { quoted = StrictUtf8.GetString(QuoteSlugSeparator(separator)); }
        catch (DecoderFallbackException) { return []; }
        title = PhpRegex.Replace("![^" + quoted + "\\pL\\pN\\s]+!u", ConvertCase(title, StringCaseMode.Lower), [], null, -1) ?? [];
        title = PhpRegex.Replace("![" + quoted + "\\s]+!u", title, separator, null, -1) ?? [];
        return TrimByteEdges(title, separator, true, true, rejectMalformed: false);
    }
    private static byte[] QuoteSlugSeparator(ReadOnlySpan<byte> value)
    {
        using var output = new MemoryStream();
        foreach (var ch in value)
        {
            if (ch == 0) { output.Write("\\000"u8); continue; }
            if (".\\+*?[^]$(){}=!<>|:-#"u8.Contains(ch)) output.WriteByte((byte)'\\');
            output.WriteByte(ch);
        }
        return output.ToArray();
    }
}
