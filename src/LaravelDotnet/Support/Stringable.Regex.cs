namespace LaravelDotnet.Support;

public partial class Stringable
{
    public IReadOnlyList<byte[]> MatchAllUtf8(string pattern) => Str.MatchAllUtf8(pattern, value);

    public Stringable ReplaceMatches(object? pattern, object? replacement, int limit = -1) =>
        New(Str.ReplaceMatchesUtf8(pattern, replacement, value, limit) ?? []);

    public Stringable ReplaceMatches(object? pattern, Func<IReadOnlyDictionary<string, string>, object?> callback, int limit = -1) =>
        New(Str.ReplaceMatchesUtf8(pattern, Str.TextRegexCallback(callback), value, limit) ?? []);

    public Stringable ReplaceMatchesUtf8(object? pattern, Func<IReadOnlyDictionary<string, byte[]>, object?> callback, int limit = -1) =>
        New(Str.ReplaceMatchesUtf8(pattern, callback, value, limit) ?? []);
}
