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
        return memo.WithTagPrefix(tags, prefix => memo.Get(prefix + key, fallback));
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
            var found = memo.GetMultiple(result.Keys.Select(key => prefix + key));
            foreach (var (key, value) in found)
                if (value is not null) result[key[prefix.Length..]] = value;
            return result;
        });
    }
}
