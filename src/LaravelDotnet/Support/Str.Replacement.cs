using System.Collections;
using System.Text;

namespace LaravelDotnet.Support;

public static partial class Str
{
    public static string Replace(object? search, object? replacement, string? subject, bool caseSensitive = true) =>
        (string)ReplaceValues(search, replacement, subject, caseSensitive);
    public static object Replace(object? search, object? replacement, object? subject, bool caseSensitive = true) =>
        ReplaceValues(search, replacement, subject, caseSensitive);
    public static string Remove(object? search, string? subject, bool caseSensitive = true) => Replace(search, "", subject, caseSensitive);
    public static object Remove(object? search, object? subject, bool caseSensitive = true) => ReplaceValues(search, "", subject, caseSensitive);

    private static bool ReplacementIterable(object? value) => value is IEnumerable && value is not string;
    private static Dictionary<string, object?> ReplacementMap(object value)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var entry in Arr.IterableEntries(value)) result[entry.Key] = entry.Value;
        return result;
    }
    private static string[] ReplacementTerms(object? value) => ReplacementIterable(value)
        ? ReplacementMap(value!).Values.Select(StringValue).ToArray() : [StringValue(value)];

    private static object ReplaceValues(object? search, object? replacement, object? subject, bool caseSensitive)
    {
        var searchArray = ReplacementIterable(search);
        var replacementArray = ReplacementIterable(replacement);
        var searches = ReplacementTerms(search);
        var replacements = ReplacementTerms(replacement);
        var subjects = ReplacementIterable(subject) ? ReplacementMap(subject!) : null;
        if (!searchArray && replacementArray) throw new ArgumentException("A scalar search requires a scalar replacement.", nameof(replacement));
        var texts = subjects is null ? [StringValue(subject)] : subjects.Values.Select(StringValue).ToArray();
        var unicode = !caseSensitive && searches.Any(term => !IsAscii(term)) && searches.Concat(replacements).Concat(texts).All(IsValidReplacementText);
        string Apply(string text)
        {
            for (var index = 0; index < searches.Length; index++)
            {
                var term = searches[index];
                if (term.Length == 0) continue;
                var next = replacementArray ? (index < replacements.Length ? replacements[index] : "") : replacements[0];
                text = caseSensitive ? text.Replace(term, next, StringComparison.Ordinal)
                    : unicode && !IsAscii(term) ? ReplaceUnicodeLiteral(text, term, next) : ReplaceAsciiLiteral(text, term, next);
            }
            return text;
        }
        if (subjects is null) return Apply(texts[0]);
        var output = subjects.Keys.Zip(texts.Select(Apply)).ToDictionary(pair => pair.First, pair => (object?)pair.Second, StringComparer.Ordinal);
        return Arr.IsList(output) ? output.Values.Cast<string>().ToArray() : output;
    }

    private static bool IsValidReplacementText(string value)
    {
        try { StrictUtf8.GetByteCount(value); return true; }
        catch (EncoderFallbackException) { return false; }
    }
    private static int ReplacementAsciiFold(int value) => value is >= 'A' and <= 'Z' ? value + 32 : value;

    private static string ReplaceAsciiLiteral(string subject, string search, string replacement)
    {
        var output = new StringBuilder(subject.Length);
        for (var index = 0; index < subject.Length;)
        {
            var matches = index + search.Length <= subject.Length;
            for (var offset = 0; matches && offset < search.Length; offset++)
                matches = ReplacementAsciiFold(subject[index + offset]) == ReplacementAsciiFold(search[offset]);
            if (matches) { output.Append(replacement); index += search.Length; }
            else output.Append(subject[index++]);
        }
        return output.ToString();
    }
    private static string ReplaceUnicodeLiteral(string subject, string search, string replacement)
    {
        var source = subject.EnumerateRunes().ToArray();
        var term = search.EnumerateRunes().Select(rune => UnicodeSimpleCaseFold.CanonicalScalar(rune.Value)).ToArray();
        var output = new StringBuilder(subject.Length);
        for (var index = 0; index < source.Length;)
        {
            var matches = index + term.Length <= source.Length;
            for (var offset = 0; matches && offset < term.Length; offset++)
                matches = UnicodeSimpleCaseFold.CanonicalScalar(source[index + offset].Value) == term[offset];
            if (matches) { output.Append(replacement); index += term.Length; }
            else output.Append(source[index++].ToString());
        }
        return output.ToString();
    }

    /// <summary>Replaces a scalar UTF-8 search while preserving malformed byte strings using PHP's ASCII fallback.</summary>
    public static byte[] ReplaceUtf8(ReadOnlySpan<byte> search, ReadOnlySpan<byte> replacement, ReadOnlySpan<byte> subject, bool caseSensitive = true)
    {
        if (!caseSensitive)
        {
            try { return StrictUtf8.GetBytes(Replace(StrictUtf8.GetString(search), StrictUtf8.GetString(replacement), StrictUtf8.GetString(subject), caseSensitive: false)); }
            catch (DecoderFallbackException) { }
        }
        if (search.IsEmpty) return subject.ToArray();
        using var output = new MemoryStream();
        for (var index = 0; index < subject.Length;)
        {
            var matches = index + search.Length <= subject.Length;
            for (var offset = 0; matches && offset < search.Length; offset++)
                matches = caseSensitive ? subject[index + offset] == search[offset]
                    : ReplacementAsciiFold(subject[index + offset]) == ReplacementAsciiFold(search[offset]);
            if (matches) { output.Write(replacement); index += search.Length; }
            else output.WriteByte(subject[index++]);
        }
        return output.ToArray();
    }
}
