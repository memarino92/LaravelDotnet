using System.Collections;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace LaravelDotnet.Support;

public static partial class Str
{
    public static bool StartsWith(object? value, object? needles) => HasAffix(value, needles, prefix: true);
    public static bool EndsWith(object? value, object? needles) => HasAffix(value, needles, prefix: false);
    public static bool DoesntStartWith(object? value, object? needles) => !StartsWith(value, needles);
    public static bool DoesntEndWith(object? value, object? needles) => !EndsWith(value, needles);

    private static bool HasAffix(object? value, object? needles, bool prefix)
    {
        if (value is null) return false;
        var text = StringValue(value);
        bool Match(object? item)
        {
            var needle = StringValue(item);
            return needle.Length > 0 && (prefix ? text.StartsWith(needle, StringComparison.Ordinal)
                : text.EndsWith(needle, StringComparison.Ordinal));
        }
        if (needles is IDictionary dictionary) needles = dictionary.Values;
        if (needles is not IEnumerable sequence || needles is string) return Match(needles);
        foreach (var item in sequence)
            if (Match(item)) return true;
        return false;
    }

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static bool IsJson(object? value)
    {
        if (value is not string text) return false;
        try
        {
            // PHP starts its 512-level depth counter at one.
            var reader = new Utf8JsonReader(StrictUtf8.GetBytes(text), new JsonReaderOptions { MaxDepth = 511 });
            if (!reader.Read()) return false;
            do
            {
                if (reader.ValueIsEscaped && reader.TokenType is JsonTokenType.PropertyName or JsonTokenType.String)
                    _ = reader.GetString(); // Validate escaped surrogate pairs.
            } while (reader.Read());
            return true;
        }
        catch (JsonException) { return false; }
        catch (EncoderFallbackException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    public static bool IsUuid(object? value)
    {
        if (value is not string { Length: 36 } text) return false;
        for (var i = 0; i < text.Length; i++)
        {
            if (i is 8 or 13 or 18 or 23)
            {
                if (text[i] != '-') return false;
            }
            else if (!char.IsAsciiHexDigit(text[i])) return false;
        }
        return true;
    }

    public static bool IsUuid(object? value, object? version)
    {
        if (version is null) return IsUuid(value);
        if (UuidDigits(value) is not { } text) return false;

        return version switch
        {
            0 or "nil" => !text.AsSpan().ContainsAnyExcept('0'),
            "max" => !text.AsSpan().ContainsAnyExcept('f', 'F'),
            int v when v is >= 1 and <= 8 => text[12] == '0' + v && text[16] is '8' or '9' or 'a' or 'A' or 'b' or 'B',
            _ => false
        };
    }

    internal static string? UuidDigits(object? value)
    {
        if (value is not string text) return null;
        if (text.StartsWith("urn:", StringComparison.OrdinalIgnoreCase)) text = text[4..];
        if (text.StartsWith("uuid:", StringComparison.OrdinalIgnoreCase)) text = text[5..];
        if (text.StartsWith('{') && text.EndsWith('}')) text = text[1..^1];
        if (IsUuid(text)) return text.Replace("-", "");
        return text.Length == 32 && text.All(char.IsAsciiHexDigit) ? text : null;
    }

    public static bool IsUlid(object? value) =>
        value is string { Length: 26 } text && text[0] is >= '0' and <= '7' &&
        !text.AsSpan(1).ContainsAnyExcept("0123456789ABCDEFGHJKMNPQRSTVWXYZabcdefghjkmnpqrstvwxyz");

    public static bool IsAscii(string? value)
    {
        // These control characters are accepted by Laravel's portable-ascii dependency.
        foreach (var c in value.AsSpan())
            if (c is not (>= ' ' and <= '~' or '\t' or '\n' or '\r' or '\u0010' or '\u0013')) return false;
        return true;
    }

    public static int SubstrCount(string value, string needle, int offset = 0, int? length = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(needle);
        var segment = offset == 0 && length is null ? value : Substr(value, offset, length);
        return segment.AsSpan().Count(needle.AsSpan());
    }

    public static (string Target, string? Method) ParseCallback(string callback, string? defaultMethod = null)
    {
        var first = callback.IndexOf('@');
        if (first < 0) return (callback, defaultMethod);
        var separator = first;
        if (callback.Contains("@anonymous\0", StringComparison.Ordinal))
        {
            separator = callback.LastIndexOf('@');
            if (separator == first) return (callback, defaultMethod);
        }
        return (callback[..separator], callback[(separator + 1)..]);
    }

    public static string[] UcSplit(string value)
    {
        var parts = new List<string>();
        var start = 0;
        var offset = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            if (offset > start && UnicodeCasing.IsUppercaseLetter(rune))
            {
                parts.Add(value[start..offset]);
                start = offset;
            }
            offset += rune.Utf16SequenceLength;
        }
        if (start < value.Length) parts.Add(value[start..]);
        return parts.ToArray();
    }

    public static string Mask(string value, string character, int index, int? length = null)
    {
        if (character.Length == 0) return value;
        var segment = Substr(value, index, length);
        if (segment.Length == 0) return value;

        var start = index < 0 ? Math.Max(0, Length(value) + index) : index;
        var offset = Utf16Offset(value, start);
        var replacement = Repeat(Substr(character, 0, 1), Length(segment));
        return string.Concat(value.AsSpan(0, offset), replacement, value.AsSpan(offset + segment.Length));
    }

    public static string Numbers(string value)
    {
        var digits = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (char.IsAsciiDigit(character)) digits.Append(character);
        }
        return digits.ToString();
    }

    public static string[] Numbers(IEnumerable<string> values) => values.Select(Numbers).ToArray();

    public static Dictionary<TKey, string> Numbers<TKey>(IReadOnlyDictionary<TKey, string> values)
        where TKey : notnull => values.ToDictionary(pair => pair.Key, pair => Numbers(pair.Value));

    public static string Squish(string value)
    {
        var text = value.AsSpan();
        while (!text.IsEmpty)
        {
            Rune.DecodeFromUtf16(text, out var rune, out var size);
            if (!IsTrimCharacter(rune)) break;
            text = text[size..];
        }
        while (!text.IsEmpty)
        {
            Rune.DecodeLastFromUtf16(text, out var rune, out var size);
            if (!IsTrimCharacter(rune)) break;
            text = text[..^size];
        }

        var result = new StringBuilder(text.Length);
        var inWhitespace = false;
        foreach (var character in text)
        {
            var whitespace = char.IsWhiteSpace(character) || character is '\u3164' or '\u1160';
            if (!whitespace || !inWhitespace) result.Append(whitespace ? ' ' : character);
            inWhitespace = whitespace;
        }
        return result.ToString();
    }

    // Laravel trims additional invisible characters only at the edges.
    private static bool IsTrimCharacter(Rune rune) => Rune.IsWhiteSpace(rune) || rune.Value is
        0 or 0x00AD or 0x034F or 0x061C or 0x115F or 0x1160 or 0x17B4 or 0x17B5 or 0x180E or
        (>= 0x200B and <= 0x200F) or (>= 0x2060 and <= 0x2065) or (>= 0x206A and <= 0x206F) or
        0x2800 or 0x3164 or 0xFEFF or 0xFFA0 or 0x1D159 or (>= 0x1D173 and <= 0x1D17A) or 0xE0020;

    public static string Words(string value, int words = 100, string end = "...")
    {
        if (words <= 0) return value;

        var index = 0;
        while (index < value.Length && char.IsWhiteSpace(value[index])) index++;
        for (var count = 0; count < words && index < value.Length; count++)
        {
            while (index < value.Length && !char.IsWhiteSpace(value[index])) index++;
            while (index < value.Length && char.IsWhiteSpace(value[index])) index++;
        }

        if (index == value.Length) return value;
        return string.Concat(value.AsSpan(0, index).TrimEnd(" \t\n\r\0\v"), end);
    }

    public static string Swap(IReadOnlyDictionary<string, string> replacements, string subject)
    {
        var candidates = replacements.Where(pair => pair.Key.Length > 0)
            .OrderByDescending(pair => pair.Key.Length).ToLookup(pair => pair.Key[0]);
        var result = new StringBuilder(subject.Length);
        for (var i = 0; i < subject.Length;)
        {
            var matched = false;
            foreach (var pair in candidates[subject[i]])
            {
                if (!subject.AsSpan(i).StartsWith(pair.Key, StringComparison.Ordinal)) continue;
                result.Append(pair.Value);
                i += pair.Key.Length;
                matched = true;
                break;
            }
            if (!matched) result.Append(subject[i++]);
        }
        return result.ToString();
    }

    public static string ReplaceArray(string search, IEnumerable replacements, string subject)
    {
        ArgumentException.ThrowIfNullOrEmpty(search);
        var source = replacements is IDictionary map ? map.Values : replacements;
        using var values = source.Cast<object?>().GetEnumerator();
        var parts = subject.Split(search, StringSplitOptions.None);
        var result = new StringBuilder(parts[0]);
        for (var i = 1; i < parts.Length; i++)
        {
            var value = values.MoveNext() ? values.Current : null;
            result.Append(ReplacementText(value, search)).Append(parts[i]);
        }
        return result.ToString();
    }

    private static string ReplacementText(object? value, string fallback)
    {
        if (value is null || value.GetType().GetMethod(nameof(ToString), Type.EmptyTypes)?.DeclaringType == typeof(object))
            return fallback;
        try { return StringValue(value); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return fallback; }
    }

    public static string ReplaceStart(object search, string replacement, string subject)
    {
        var prefix = StringValue(search);
        return prefix.Length > 0 && subject.StartsWith(prefix, StringComparison.Ordinal)
            ? string.Concat(replacement, subject.AsSpan(prefix.Length)) : subject;
    }

    public static string ReplaceEnd(object search, string replacement, string subject)
    {
        var suffix = StringValue(search);
        return suffix.Length > 0 && subject.EndsWith(suffix, StringComparison.Ordinal)
            ? string.Concat(subject.AsSpan(0, subject.Length - suffix.Length), replacement) : subject;
    }

    public static string ReplaceFirst(object search, string replacement, string subject) =>
        ReplaceOccurrence(StringValue(search), replacement, subject, last: false);

    public static string ReplaceLast(object search, string replacement, string subject) =>
        ReplaceOccurrence(StringValue(search), replacement, subject, last: true);

    private static string ReplaceOccurrence(string search, string replacement, string subject, bool last)
    {
        if (search.Length == 0) return subject;
        var index = last ? subject.LastIndexOf(search, StringComparison.Ordinal) : subject.IndexOf(search, StringComparison.Ordinal);
        return index < 0 ? subject : string.Concat(subject.AsSpan(0, index), replacement, subject.AsSpan(index + search.Length));
    }

    public static int Length(string value) => value.EnumerateRunes().Count();

    public static string PadLeft(string value, int length, string pad = " ") =>
        Pad(value, length, pad, StringAlignment.LeftPadding);

    public static string PadRight(string value, int length, string pad = " ") =>
        Pad(value, length, pad, StringAlignment.RightPadding);

    public static string PadBoth(string value, int length, string pad = " ") =>
        Pad(value, length, pad, StringAlignment.Both);

    private enum StringAlignment { LeftPadding, RightPadding, Both }

    private static string Pad(string value, int length, string pad, StringAlignment alignment)
    {
        ArgumentException.ThrowIfNullOrEmpty(pad);
        var current = Length(value);
        if (length <= current) return value;
        var extra = length - current;
        var left = alignment switch
        {
            StringAlignment.LeftPadding => extra,
            StringAlignment.RightPadding => 0,
            _ => extra / 2
        };
        var patternLength = Length(pad);
        string Padding(int count) => Repeat(pad, count / patternLength) +
            (count % patternLength == 0 ? "" : Substr(pad, 0, count % patternLength));
        return Padding(left) + value + Padding(extra - left);
    }

    public static int? Position(string value, string needle, int offset = 0)
    {
        if (offset != 0)
        {
            var count = Length(value);
            if (offset < -count || offset > count) throw new ArgumentOutOfRangeException(nameof(offset));
            if (offset < 0) offset += count;
        }
        var start = Utf16Offset(value.AsSpan(), offset);
        var match = value.IndexOf(needle, start, StringComparison.Ordinal);
        if (match < 0) return null;
        foreach (var rune in value.AsSpan(start, match - start).EnumerateRunes()) offset++;
        return offset;
    }

    public static string Take(string value, int limit) =>
        limit < 0 ? Substr(value, limit) : Substr(value, 0, limit);

    public static string Substr(string value, int start, int? length = null)
    {
        var count = Length(value);
        var first = start < 0 ? Math.Max(0, count + start) : Math.Min(start, count);
        var size = length switch
        {
            null => count - first,
            < 0 => Math.Max(0, count + length.Value - first),
            _ => Math.Min(count - first, length.Value)
        };
        if (size == 0) return "";
        var offset = Utf16Offset(value.AsSpan(), first);
        return value.Substring(offset, Utf16Offset(value.AsSpan(offset), size));
    }

    private static int Utf16Offset(ReadOnlySpan<char> text, int codePoints)
    {
        var offset = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            if (codePoints-- == 0) break;
            offset += rune.Utf16SequenceLength;
        }
        return offset;
    }

    public static string? CharAt(string value, int index)
    {
        if (index < 0) index += Length(value);
        if (index < 0 || index >= value.Length) return null;
        foreach (var rune in value.EnumerateRunes())
            if (index-- == 0) return rune.ToString();
        return null;
    }

    public static string Repeat(string value, int times)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(times);
        if (times == 0 || value.Length == 0) return "";
        if (times == 1) return value;
        return string.Create(checked(value.Length * times), value, static (destination, text) =>
        {
            for (var offset = 0; offset < destination.Length; offset += text.Length)
                text.AsSpan().CopyTo(destination[offset..]);
        });
    }

    public static string Reverse(string value) =>
        string.Create(value.Length, value, static (destination, text) =>
        {
            var offset = destination.Length;
            foreach (var rune in text.EnumerateRunes())
            {
                offset -= rune.Utf16SequenceLength;
                rune.EncodeToUtf16(destination[offset..]);
            }
        });

    public static string Start(string value, string prefix)
    {
        if (prefix.Length == 0) return value;
        if (!value.StartsWith(prefix, StringComparison.Ordinal)) return prefix + value;
        var offset = prefix.Length;
        while (value.AsSpan(offset).StartsWith(prefix, StringComparison.Ordinal)) offset += prefix.Length;
        return value[(offset - prefix.Length)..];
    }

    public static string Finish(string value, string suffix)
    {
        if (suffix.Length == 0) return value;
        if (!value.EndsWith(suffix, StringComparison.Ordinal)) return value + suffix;
        var end = value.Length - suffix.Length;
        while (value.AsSpan(0, end).EndsWith(suffix, StringComparison.Ordinal)) end -= suffix.Length;
        return value[..(end + suffix.Length)];
    }

    public static string Wrap(string value, string before, string? after = null) =>
        before + value + (after ?? before);

    public static string Unwrap(string value, string before, string? after = null) =>
        ChopEnd(ChopStart(value, before), after ?? before);

    public static string Between(string subject, object from, object to) => BetweenCore(subject, from, to, last: true);
    public static string BetweenFirst(string subject, object from, object to) => BetweenCore(subject, from, to, last: false);

    private static string BetweenCore(string subject, object from, object to, bool last)
    {
        var start = StringValue(from);
        var end = StringValue(to);
        if (start.Length == 0 || end.Length == 0) return subject;
        return SliceAt(After(subject, start), end, last, after: false);
    }

    public static string Before(string subject, string delimiter) => SliceAt(subject, delimiter, last: false, after: false);
    public static string BeforeLast(string subject, string delimiter) => SliceAt(subject, delimiter, last: true, after: false);
    public static string After(string subject, string delimiter) => SliceAt(subject, delimiter, last: false, after: true);
    public static string AfterLast(string subject, string delimiter) => SliceAt(subject, delimiter, last: true, after: true);

    public static string Before(string subject, long delimiter) => Before(subject, delimiter.ToString(CultureInfo.InvariantCulture));
    public static string BeforeLast(string subject, long delimiter) => BeforeLast(subject, delimiter.ToString(CultureInfo.InvariantCulture));
    public static string After(string subject, long delimiter) => After(subject, delimiter.ToString(CultureInfo.InvariantCulture));
    public static string AfterLast(string subject, long delimiter) => AfterLast(subject, delimiter.ToString(CultureInfo.InvariantCulture));

    private static string SliceAt(string subject, string delimiter, bool last, bool after)
    {
        if (delimiter.Length == 0) return subject;
        var index = last ? subject.LastIndexOf(delimiter, StringComparison.Ordinal) : subject.IndexOf(delimiter, StringComparison.Ordinal);
        if (index < 0) return subject;
        return after ? subject[(index + delimiter.Length)..] : subject[..index];
    }

    public static string ChopStart(string subject, params string[] prefixes)
    {
        foreach (var prefix in prefixes)
            if (prefix.Length > 0 && subject.StartsWith(prefix, StringComparison.Ordinal))
                return subject[prefix.Length..];
        return subject;
    }

    public static string ChopEnd(string subject, params string[] suffixes)
    {
        foreach (var suffix in suffixes)
            if (suffix.Length > 0 && subject.EndsWith(suffix, StringComparison.Ordinal))
                return subject[..^suffix.Length];
        return subject;
    }

    public static string Singular(string word) => EnglishInflector.Singular.Inflect(word);

    public static string Plural(string word, long count = 2, bool prependCount = false)
    {
        var value = count is 1 or -1 || !Pluralizable(word) ? word : EnglishInflector.Plural.Inflect(word);
        return prependCount ? count.ToString("N0", CultureInfo.InvariantCulture) + " " + value : value;
    }

    public static string Plural<T>(string word, IReadOnlyCollection<T> items, bool prependCount = false) =>
        Plural(word, items.Count, prependCount);

    public static string PluralPascal(string word, long count = 2)
    {
        var last = word.AsSpan().LastIndexOfAnyInRange('A', 'Z');
        return last <= 0 ? Plural(word, count) : word[..last] + Plural(word[last..], count);
    }

    public static string PluralPascal<T>(string word, IReadOnlyCollection<T> items) => PluralPascal(word, items.Count);

    public static string PluralStudly(string word, long count = 2) => PluralPascal(word, count);
    public static string PluralStudly<T>(string word, IReadOnlyCollection<T> items) => PluralPascal(word, items.Count);

    private static bool Pluralizable(string word)
    {
        if (word.Equals("recommended", StringComparison.OrdinalIgnoreCase) ||
            word.Equals("related", StringComparison.OrdinalIgnoreCase)) return false;
        // Laravel accepts a trailing ASCII letter/digit or a non-ASCII BMP code point.
        var text = word.AsSpan();
        if (text.EndsWith("\n")) text = text[..^1];
        return !text.IsEmpty && !text.Contains('\n') && (char.IsAsciiLetterOrDigit(text[^1]) ||
            (text[^1] >= 0x80 && !char.IsSurrogate(text[^1])));
    }

    /// <summary>Matches the entire value. Each asterisk matches zero or more characters, including newlines.</summary>
    public static bool Is(string? pattern, object? value, bool ignoreCase = false) =>
        Matches(pattern ?? "", StringValue(value), ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    public static bool IsAny(IEnumerable<string?> patterns, object? value, bool ignoreCase = false)
    {
        var text = StringValue(value);
        var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return patterns.Any(pattern => Matches(pattern ?? "", text, comparison));
    }

    internal static string StringValue(object? value) => value switch
    {
        true => "1", false or null => "",
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
    };

    private static bool Matches(string pattern, string value, StringComparison comparison)
    {
        var firstStar = pattern.IndexOf('*');
        if (firstStar < 0) return string.Equals(pattern, value, comparison);
        var lastStar = pattern.LastIndexOf('*');
        var prefix = pattern.AsSpan(0, firstStar);
        var suffix = pattern.AsSpan(lastStar + 1);
        var remaining = value.AsSpan();
        if (prefix.Length + suffix.Length > remaining.Length ||
            !remaining.StartsWith(prefix, comparison) || !remaining.EndsWith(suffix, comparison)) return false;
        remaining = remaining[prefix.Length..(remaining.Length - suffix.Length)];
        var index = firstStar;
        while (index < lastStar)
        {
            var nextStar = pattern.IndexOf('*', index + 1);
            var literal = pattern.AsSpan(index + 1, nextStar - index - 1);
            var match = remaining.IndexOf(literal, comparison);
            if (match < 0) return false;
            remaining = remaining[(match + literal.Length)..];
            index = nextStar;
        }
        return true;
    }
}
