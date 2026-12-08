using LaravelDotnet.Support;

namespace LaravelDotnet.Cache;

public sealed partial class CacheRepository
{
    public string String(string key, string? fallback = null)
    {
        var value = Get(key, fallback);
        return value as string ?? throw WrongType(key, "a string", value);
    }

    public bool Boolean(string key, bool? fallback = null)
    {
        var value = Get(key, fallback);
        return value is bool flag ? flag : throw WrongType(key, "a boolean", value);
    }

    public Dictionary<string, object?> Array(string key, object? fallback = null)
    {
        var value = Get(key, fallback);
        return Arr.Accessible(value) ? Arr.Wrap(value) : throw WrongType(key, "an array", value);
    }

    private static ArgumentException WrongType(string key, string expected, object? value) =>
        new($"Cache value for key [{key}] must be {expected}, {value?.GetType().Name ?? "null"} given.");
}
