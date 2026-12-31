using System.Collections;

namespace LaravelDotnet.Support;

public static partial class Str
{
    public static bool Contains(string? haystack, object? needles, bool ignoreCase = false)
    {
        if (haystack is null) return false;
        var text = ignoreCase ? Lower(haystack) : haystack;
        if (needles is null) return false;
        if (needles is not IEnumerable || needles is string) return ContainsNeedle(text, needles, ignoreCase);
        foreach (var entry in Arr.IterableEntries(needles))
            if (ContainsNeedle(text, entry.Value, ignoreCase)) return true;
        return false;
    }

    public static bool ContainsAll(string? haystack, object needles, bool ignoreCase = false)
    {
        ArgumentNullException.ThrowIfNull(needles);
        if (needles is not IEnumerable || needles is string) throw new ArgumentException("ContainsAll requires an iterable of strings.", nameof(needles));
        var text = haystack is not null && ignoreCase ? Lower(haystack) : haystack;
        var any = false;
        foreach (var entry in Arr.IterableEntries(needles))
        {
            any = true;
            if (text is null || !ContainsNeedle(text, entry.Value, ignoreCase)) return false;
        }
        return any;
    }

    public static bool DoesntContain(string? haystack, object? needles, bool ignoreCase = false) => !Contains(haystack, needles, ignoreCase);

    private static bool ContainsNeedle(string haystack, object? value, bool ignoreCase)
    {
        var needle = StringValue(value);
        if (ignoreCase) needle = Lower(needle);
        return needle.Length > 0 && haystack.Contains(needle, StringComparison.Ordinal);
    }
}
