using LaravelDotnet.Support;

namespace LaravelDotnet.Cache;

public sealed class MemoizedTaggedCache
{
    private readonly MemoizedCacheStore memo;
    private readonly TaggedCache tags;

    internal MemoizedTaggedCache(MemoizedCacheStore memo, TaggedCache tags)
    {
        this.memo = memo;
        this.tags = tags;
    }

    public object? Get(string key, object? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        return memo.WithTagPrefix(tags, prefix => memo.GetTagged(prefix + key, fallback));
    }

    public object? Get<T>(T key, object? fallback = null) where T : struct, Enum => Get(EnumNames<T>.Key(key), fallback);

    public object? GetOrElse(string key, Func<object?> fallback) => Get(key) ?? fallback();

    public Dictionary<string, object?> GetMultipleOrElse(IEnumerable<string> keys, Func<object?> fallback)
    {
        var result = GetMultiple(keys);
        foreach (var key in result.Keys) result[key] ??= fallback();
        return result;
    }
    public bool Put<T>(T key, object? value, TimeSpan? ttl = null) where T : struct, Enum => Put(EnumNames<T>.Key(key), value, ttl);
    public bool Add<T>(T key, object? value, TimeSpan? ttl = null) where T : struct, Enum => Add(EnumNames<T>.Key(key), value, ttl);
    public bool Touch<T>(T key, TimeSpan ttl) where T : struct, Enum => Touch(EnumNames<T>.Key(key), ttl);
    public bool Forget<T>(T key) where T : struct, Enum => Forget(EnumNames<T>.Key(key));
    public long Increment<T>(T key, long amount = 1) where T : struct, Enum => Increment(EnumNames<T>.Key(key), amount);
    public long Decrement<T>(T key, long amount = 1) where T : struct, Enum => Decrement(EnumNames<T>.Key(key), amount);
    public Dictionary<string, object?> GetMultiple<T>(IEnumerable<T> keys, object? fallback = null) where T : struct, Enum =>
        GetMultiple(keys.Select(EnumNames<T>.Key), fallback);

    public bool Put(string key, object? value, TimeSpan? ttl = null) =>
        WithKey(key, physical => memo.Put(physical, value, ttl));

    public bool PutMany(IReadOnlyDictionary<string, object?> entries, TimeSpan? ttl = null)
    {
        var batch = new Dictionary<string, object?>(entries, StringComparer.Ordinal);
        return memo.WithTagPrefix(tags, prefix =>
            memo.PutMany(batch.ToDictionary(pair => prefix + pair.Key, pair => pair.Value, StringComparer.Ordinal), ttl));
    }

    public bool Add(string key, object? value, TimeSpan? ttl = null) =>
        WithKey(key, physical => memo.Add(physical, value, ttl));

    public bool Touch(string key, TimeSpan ttl) => WithKey(key, physical => memo.Touch(physical, ttl));
    public bool Forget(string key) => WithKey(key, memo.Forget);
    public bool Flush() => memo.FlushTags(tags);
    public bool Clear() => memo.Clear();
    public long Increment(string key, long amount = 1) => WithKey(key, physical => memo.Increment(physical, amount));
    public long Decrement(string key, long amount = 1) => WithKey(key, physical => memo.Decrement(physical, amount));

    private T WithKey<T>(string key, Func<string, T> action)
    {
        ArgumentNullException.ThrowIfNull(key);
        return memo.WithTagPrefix(tags, prefix => action(prefix + key));
    }

    public Dictionary<string, object?> GetMultiple(IEnumerable<string> keys, object? fallback = null)
    {
        var defaults = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var key in keys) defaults[key] = fallback;
        return Many(defaults);
    }

    public Dictionary<string, object?> Many(IReadOnlyDictionary<string, object?> defaults)
    {
        var result = new Dictionary<string, object?>(defaults, StringComparer.Ordinal);
        return memo.WithTagPrefix(tags, prefix =>
        {
            var found = memo.GetTaggedMultiple(result.Keys.Select(key => prefix + key));
            foreach (var (key, value) in found)
                if (value is not null) result[key[prefix.Length..]] = value;
            return result;
        });
    }
}
