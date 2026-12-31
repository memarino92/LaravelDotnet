using System.Globalization;

namespace LaravelDotnet.Support;

public static partial class Str
{
    public static string SubstrReplace(string value, object? replacement, int offset = 0, int? length = null)
    {
        ArgumentNullException.ThrowIfNull(value);
        var terms = ReplacementTerms(replacement);
        return ReplaceSubstring(value, terms.Length > 0 ? terms[0] : "", offset, length);
    }

    public static object SubstrReplace(object values, object? replacement, object? offset = null, object? length = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        var offsetArray = ReplacementIterable(offset);
        var lengthArray = ReplacementIterable(length);
        if (!ReplacementIterable(values))
        {
            if (offsetArray || lengthArray) throw new ArgumentException("Offset and length arrays require an iterable subject.");
            return SubstrReplace(StringValue(values), replacement, SubstringOffset(offset), SubstringLength(length));
        }
        var terms = ReplacementTerms(replacement);
        var termArray = ReplacementIterable(replacement);
        var offsets = offsetArray ? ReplacementMap(offset!).Values.ToArray() : null;
        var lengths = lengthArray ? ReplacementMap(length!).Values.ToArray() : null;
        var subjects = ReplacementMap(values);
        var output = new Dictionary<string, object?>(StringComparer.Ordinal);
        var position = 0;
        foreach (var entry in subjects)
        {
            var next = termArray ? (position < terms.Length ? terms[position] : "") : terms[0];
            var start = SubstringOffset(offsets is null ? offset : position < offsets.Length ? offsets[position] : null);
            var size = SubstringLength(lengths is null ? length : position < lengths.Length ? lengths[position] : null);
            output[entry.Key] = ReplaceSubstring(StringValue(entry.Value), next, start, size);
            position++;
        }
        return Arr.IsList(output) ? output.Values.Cast<string>().ToArray() : output;
    }

    private static int SubstringOffset(object? value) => value is null ? 0 : Convert.ToInt32(value, CultureInfo.InvariantCulture);
    private static int? SubstringLength(object? value) => value is null ? null : Convert.ToInt32(value, CultureInfo.InvariantCulture);
    private static string ReplaceSubstring(string value, string replacement, int offset, int? length) =>
        Substr(value, 0, offset) + replacement + Substr(Substr(value, offset), length ?? Length(value));
}
