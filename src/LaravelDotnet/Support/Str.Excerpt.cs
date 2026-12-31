using System.Text;

namespace LaravelDotnet.Support;

public static partial class Str
{
    public static string? Excerpt(string? text, string? phrase = "", int radius = 100, string? omission = "...")
    {
        text ??= "";
        phrase ??= "";
        omission ??= "...";
        if (!IsValidReplacementText(text) || !IsValidReplacementText(phrase)) return null;
        var match = FindExcerptPhrase(text, phrase);
        if (match is null) return null;
        var (start, end, tailEnd) = match.Value;
        var prefix = text[..start].AsSpan().TrimStart(LimitTrimCharacters).ToString();
        var suffix = text[end..tailEnd].AsSpan().TrimEnd(LimitTrimCharacters).ToString();
        var prefixSlice = radius < 0 ? "" : Substr(prefix, Math.Max(Length(prefix) - radius, 0), radius);
        var before = TrimExcerptSide(prefixSlice, leading: true);
        if (before != prefix) before = omission + before;
        var after = TrimExcerptSide(Substr(suffix, 0, radius), leading: false);
        if (after != suffix) after += omission;
        return before + text[start..end] + after;
    }

    private static (int Start, int End, int TailEnd)? FindExcerptPhrase(string text, string phrase)
    {
        var source = text.EnumerateRunes().ToArray();
        var term = phrase.EnumerateRunes().Select(rune => UnicodeSimpleCaseFold.CanonicalScalar(rune.Value)).ToArray();
        var offsets = new int[source.Length + 1];
        for (var index = 0; index < source.Length; index++) offsets[index + 1] = offsets[index] + source[index].Utf16SequenceLength;
        for (var position = 0; position <= source.Length - term.Length; position++)
        {
            // The pinned expression uses non-dotall anchors; only the phrase can span interior LF characters.
            if (position > 0 && source[position - 1].Value == '\n') break;
            var matches = true;
            for (var offset = 0; matches && offset < term.Length; offset++)
                matches = UnicodeSimpleCaseFold.CanonicalScalar(source[position + offset].Value) == term[offset];
            if (!matches) continue;
            var end = offsets[position + term.Length];
            var newline = text.IndexOf('\n', end);
            if (newline >= 0 && newline != text.Length - 1) continue;
            return (offsets[position], end, newline >= 0 ? newline : text.Length);
        }
        return null;
    }

    private static string TrimExcerptSide(string value, bool leading)
    {
        var text = value.AsSpan();
        while (!text.IsEmpty)
        {
            Rune rune;
            int size;
            if (leading) Rune.DecodeFromUtf16(text, out rune, out size);
            else Rune.DecodeLastFromUtf16(text, out rune, out size);
            if (!IsTrimCharacter(rune)) break;
            text = leading ? text[size..] : text[..^size];
        }
        return text.ToString();
    }
}
