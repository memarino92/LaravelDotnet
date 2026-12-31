using System.Collections;

namespace LaravelDotnet.Support;

public static partial class Str
{
    public static string? ReplaceMatches(object? pattern, object? replacement, string? subject, int limit = -1) =>
        (string?)ReplaceRegexValues(pattern, replacement, subject, null, limit);

    public static object? ReplaceMatches(object? pattern, object? replacement, object? subject, int limit = -1) =>
        ReplaceRegexValues(pattern, replacement, subject, null, limit);

    public static string? ReplaceMatches(object? pattern, Func<IReadOnlyDictionary<string, string>, object?> callback, string? subject, int limit = -1) =>
        (string?)ReplaceRegexValues(pattern, null, subject, TextRegexCallback(callback), limit);

    public static object? ReplaceMatches(object? pattern, Func<IReadOnlyDictionary<string, string>, object?> callback, object? subject, int limit = -1) =>
        ReplaceRegexValues(pattern, null, subject, TextRegexCallback(callback), limit);

    public static byte[]? ReplaceMatchesUtf8(object? pattern, object? replacement, ReadOnlySpan<byte> subject, int limit = -1) =>
        ReplaceRegexBytes(PrepareRegexReplacement(pattern, replacement, null, limit), subject.ToArray());

    public static byte[]? ReplaceMatchesUtf8(object? pattern, ReadOnlySpan<byte> replacement, ReadOnlySpan<byte> subject, int limit = -1) =>
        ReplaceRegexBytes(PrepareRegexReplacement(pattern, replacement.ToArray(), null, limit), subject.ToArray());

    public static byte[]? ReplaceMatchesUtf8(object? pattern, Func<IReadOnlyDictionary<string, byte[]>, object?> callback, ReadOnlySpan<byte> subject, int limit = -1)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return ReplaceRegexBytes(PrepareRegexReplacement(pattern, null, callback, limit), subject.ToArray());
    }

    public static IReadOnlyDictionary<string, byte[]> ReplaceMatchesManyUtf8(object? pattern, object? replacement,
        IReadOnlyDictionary<string, byte[]> subjects, int limit = -1) =>
        ReplaceRegexMany(PrepareRegexReplacement(pattern, replacement, null, limit), subjects);

    public static IReadOnlyDictionary<string, byte[]> ReplaceMatchesManyUtf8(object? pattern,
        Func<IReadOnlyDictionary<string, byte[]>, object?> callback, IReadOnlyDictionary<string, byte[]> subjects, int limit = -1)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return ReplaceRegexMany(PrepareRegexReplacement(pattern, null, callback, limit), subjects);
    }

    private static IReadOnlyDictionary<string, byte[]> ReplaceRegexMany(RegexReplacementPlan plan, IReadOnlyDictionary<string, byte[]> subjects)
    {
        ArgumentNullException.ThrowIfNull(subjects);
        var snapshot = subjects.Select(entry => new KeyValuePair<string, byte[]>(entry.Key, (byte[])entry.Value.Clone())).ToArray();
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var entry in snapshot)
            if (ReplaceRegexBytes(plan, entry.Value) is { } bytes) result[entry.Key] = bytes;
        return result;
    }

    internal static Func<IReadOnlyDictionary<string, byte[]>, object?> TextRegexCallback(Func<IReadOnlyDictionary<string, string>, object?> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return captures => callback(captures.ToDictionary(entry => entry.Key, entry => StrictUtf8.GetString(entry.Value), StringComparer.Ordinal));
    }

    internal static byte[] RegexValueBytes(object? value) => value is IEnumerable and not string and not byte[] and not IJsonable
        ? "Array"u8.ToArray() : Of(value).ToBytes();

    private static object? ReplaceRegexValues(object? pattern, object? replacement, object? subject,
        Func<IReadOnlyDictionary<string, byte[]>, object?>? callback, int limit)
    {
        var plan = PrepareRegexReplacement(pattern, replacement, callback, limit);
        string? Apply(object? value)
        {
            var result = ReplaceRegexBytes(plan, RegexValueBytes(value));
            return result is null ? null : StrictUtf8.GetString(result);
        }
        if (!ReplacementIterable(subject)) return Apply(subject);
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        var snapshot = ReplacementMap(subject!).Select(entry => new KeyValuePair<string, object?>(entry.Key,
            entry.Value is byte[] bytes ? (byte[])bytes.Clone() : entry.Value)).ToArray();
        foreach (var entry in snapshot)
            if (Apply(entry.Value) is { } text) result[entry.Key] = text;
        return Arr.IsList(result) ? result.Values.Cast<string>().ToArray() : result;
    }

    private sealed record RegexReplacementPlan(string[] Patterns, byte[][] Replacements, bool ReplacementArray,
        Func<IReadOnlyDictionary<string, byte[]>, object?>? Callback, int Limit);

    private static RegexReplacementPlan PrepareRegexReplacement(object? pattern, object? replacement,
        Func<IReadOnlyDictionary<string, byte[]>, object?>? callback, int limit)
    {
        var patternArray = ReplacementIterable(pattern);
        var replacementArray = replacement is not byte[] && ReplacementIterable(replacement);
        if (callback is null && !patternArray && replacementArray)
            throw new ArgumentException("A scalar pattern requires a scalar replacement.", nameof(replacement));
        var patterns = patternArray ? ReplacementMap(pattern!).Values.ToArray() : [pattern];
        var replacements = replacementArray ? ReplacementMap(replacement!).Values.ToArray() : [replacement];
        return new(patterns.Select(value => StrictUtf8.GetString(RegexValueBytes(value))).ToArray(),
            replacements.Select(RegexValueBytes).ToArray(), replacementArray, callback, limit);
    }

    private static byte[]? ReplaceRegexBytes(RegexReplacementPlan plan, byte[] subject)
    {
        byte[]? result = subject;
        for (var index = 0; index < plan.Patterns.Length && result is not null; index++)
        {
            var bytes = plan.Callback is not null ? [] : plan.ReplacementArray
                ? index < plan.Replacements.Length ? plan.Replacements[index] : []
                : plan.Replacements[0];
            result = PhpRegex.Replace(plan.Patterns[index], result, bytes, plan.Callback, plan.Limit);
        }
        return result;
    }
}
