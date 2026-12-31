using System.Collections;

namespace LaravelDotnet.Support;

public static partial class Str
{
    public static string Match(string pattern, string? subject) => StrictUtf8.GetString(MatchUtf8(pattern, StrictUtf8.GetBytes(subject ?? "")));

    public static byte[] MatchUtf8(string pattern, ReadOnlySpan<byte> subject) => PhpRegex.Match(pattern, subject);

    public static Collection MatchAll(string pattern, string? subject) =>
        new(MatchAllUtf8(pattern, StrictUtf8.GetBytes(subject ?? "")).Select(bytes => StrictUtf8.GetString(bytes)));

    public static IReadOnlyList<byte[]> MatchAllUtf8(string pattern, ReadOnlySpan<byte> subject) => PhpRegex.MatchAll(pattern, subject);

    public static bool IsMatch(object? patterns, object? value) => IsMatchUtf8(patterns, Of(value).ToBytes());

    public static bool IsMatchUtf8(object? patterns, ReadOnlySpan<byte> value)
    {
        if (patterns is IEnumerable sequence and not string)
        {
            foreach (var entry in Arr.IterableEntries(sequence))
                if (PhpRegex.IsMatch(StringValue(entry.Value), value)) return true;
            return false;
        }
        return PhpRegex.IsMatch(StringValue(patterns), value);
    }
}
