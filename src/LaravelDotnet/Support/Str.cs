using System.Globalization;

namespace LaravelDotnet.Support;

public static class Str
{
    public static string Singular(string word) => EnglishInflector.Singular(word);

    /// <summary>Matches the entire value. Each asterisk matches zero or more characters, including newlines.</summary>
    public static bool Is(string? pattern, object? value, bool ignoreCase = false) =>
        Matches(pattern ?? "", StringValue(value), ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    public static bool IsAny(IEnumerable<string?> patterns, object? value, bool ignoreCase = false)
    {
        var text = StringValue(value);
        var comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return patterns.Any(pattern => Matches(pattern ?? "", text, comparison));
    }

    private static string StringValue(object? value) => value switch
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
