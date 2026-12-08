namespace LaravelDotnet.Cache;

public sealed class MemoizedCacheStore
{
    private readonly CacheRepository repository;
    private readonly Dictionary<string, object?> values = new(StringComparer.Ordinal);
    private readonly Lock gate = new();

    internal MemoizedCacheStore(CacheRepository repository) => this.repository = repository;

    public object? Get(string key, object? fallback = null)
    {
        lock (gate)
        {
            if (!values.TryGetValue(key, out var value)) values[key] = value = repository.Get(key);
            return value ?? fallback;
        }
    }

    public Dictionary<string, object?> GetMultiple(IEnumerable<string> keys, object? fallback = null)
    {
        var requested = keys.Distinct(StringComparer.Ordinal).ToArray();
        lock (gate)
        {
            var missing = requested.Where(key => !values.ContainsKey(key)).ToArray();
            if (missing.Length > 0)
                foreach (var pair in repository.Many(missing)) values.Add(pair.Key, pair.Value);
            return requested.ToDictionary(key => key, key => values[key] ?? fallback, StringComparer.Ordinal);
        }
    }
}
