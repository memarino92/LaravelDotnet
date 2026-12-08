namespace LaravelDotnet.Cache;

public sealed class MemoizedCacheStore
{
    private readonly CacheRepository repository;
    private readonly Dictionary<string, object?> values = new(StringComparer.Ordinal);
    private readonly Dictionary<string, object?> taggedValues = new(StringComparer.Ordinal);
    private readonly Lock gate = new();
    private readonly Dictionary<string, MemoizedTaggedCache> tagged = new(StringComparer.Ordinal);

    public MemoizedTaggedCache Tags(params string[] names)
    {
        var identity = System.Text.Json.JsonSerializer.Serialize(names);
        lock (gate)
        {
            if (!tagged.TryGetValue(identity, out var view))
                tagged[identity] = view = new(this, repository.Tags(names));
            return view;
        }
    }

    internal T WithTagPrefix<T>(TaggedCache tags, Func<string, T> operation)
    {
        lock (gate)
        lock (repository.Store.SyncRoot)
            return operation(tags.NamespacePrefix());
    }

    internal MemoizedCacheStore(CacheRepository repository) => this.repository = repository;

    internal bool FlushTags(TaggedCache tags)
    {
        lock (gate)
        {
            taggedValues.Clear();
            return tags.Clear();
        }
    }

    public ArrayCacheStore.CacheLock Lock(string name, TimeSpan duration = default, string? owner = null) =>
        repository.Store.Lock(name, duration, owner);

    public ArrayCacheStore.CacheLock RestoreLock(string name, string owner) => repository.Store.RestoreLock(name, owner);

    public bool SupportsFlushingLocks => repository.SupportsFlushingLocks;
    public bool FlushLocks() => repository.FlushLocks();

    public bool Put(string key, object? value, TimeSpan? ttl = null) =>
        Invalidate(key, () => repository.Put(key, value, ttl));

    public bool Add(string key, object? value, TimeSpan? ttl = null) =>
        Invalidate(key, () => repository.Add(key, value, ttl));

    public bool PutMany(IReadOnlyDictionary<string, object?> entries, TimeSpan? ttl = null)
    {
        lock (gate)
        {
            foreach (var key in entries.Keys) InvalidateKey(key);
            return repository.PutMany(entries, ttl);
        }
    }

    public bool Forget(string key) => Invalidate(key, () => repository.Forget(key));

    public bool Touch(string key, TimeSpan ttl) => Invalidate(key, () => repository.Touch(key, ttl));

    public long Increment(string key, long amount = 1) => Invalidate(key, () => repository.Store.Increment(key, amount));

    public long Decrement(string key, long amount = 1) => Invalidate(key, () => repository.Store.Decrement(key, amount));

    private T Invalidate<T>(string key, Func<T> write)
    {
        lock (gate)
        {
            InvalidateKey(key);
            return write();
        }
    }

    public bool Clear()
    {
        lock (gate)
        {
            values.Clear();
            taggedValues.Clear();
            return repository.Clear();
        }
    }

    private void InvalidateKey(string key)
    {
        values.Remove(key);
        taggedValues.Remove(key);
    }

    public object? Get(string key, object? fallback = null) => Read(values, key, fallback);

    internal object? GetTagged(string key, object? fallback) => Read(taggedValues, key, fallback);

    private object? Read(Dictionary<string, object?> cache, string key, object? fallback)
    {
        lock (gate)
        {
            if (!cache.TryGetValue(key, out var value)) cache[key] = value = repository.Get(key);
            return value ?? fallback;
        }
    }

    public Dictionary<string, object?> GetMultiple(IEnumerable<string> keys, object? fallback = null) =>
        ReadMultiple(values, keys, fallback);

    internal Dictionary<string, object?> GetTaggedMultiple(IEnumerable<string> keys) => ReadMultiple(taggedValues, keys, null);

    private Dictionary<string, object?> ReadMultiple(Dictionary<string, object?> cache, IEnumerable<string> keys, object? fallback)
    {
        var requested = keys.Distinct(StringComparer.Ordinal).ToArray();
        lock (gate)
        {
            var missing = requested.Where(key => !cache.ContainsKey(key)).ToArray();
            if (missing.Length > 0)
                foreach (var pair in repository.Many(missing)) cache.Add(pair.Key, pair.Value);
            return requested.ToDictionary(key => key, key => cache[key] ?? fallback, StringComparer.Ordinal);
        }
    }
}
