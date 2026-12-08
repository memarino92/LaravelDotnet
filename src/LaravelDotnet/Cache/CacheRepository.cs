namespace LaravelDotnet.Cache;

/// <summary>Laravel application-level cache reads, writes, and cache-aside callbacks.</summary>
public sealed partial class CacheRepository(ArrayCacheStore store)
{
    public ArrayCacheStore Store { get; } = store ?? throw new ArgumentNullException(nameof(store));

    public MemoizedCacheStore CreateMemoizedStore() => new(this);

    public TaggedCache Tags(params string[] names) => new(this, names);

    private readonly Lock settingsLock = new();
    private TimeSpan? defaultCacheTime = TimeSpan.FromHours(1);

    public TimeSpan? DefaultCacheTime
    {
        get { lock (settingsLock) return defaultCacheTime; }
        set { lock (settingsLock) defaultCacheTime = value; }
    }

    public object? this[string key]
    {
        get => Get(key);
        set => Put(key, value, DefaultCacheTime);
    }

    public Task<T> WithoutOverlappingAsync<T>(string key, Func<CancellationToken, Task<T>> callback,
        TimeSpan lockFor = default, TimeSpan? waitFor = null, string? owner = null, CancellationToken cancellationToken = default) =>
        Store.Lock(key, lockFor, owner).BlockAsync(waitFor ?? TimeSpan.FromSeconds(10), callback, cancellationToken);

    public bool Has(string key) => Store.Get(key) is not null;
    public bool Missing(string key) => !Has(key);
    public object? Get(string key, object? fallback = null) => Store.Get(key) ?? fallback;
    public object? GetOrElse(string key, Func<object?> fallback) => Store.Get(key) ?? fallback();

    public Dictionary<string, object?> Many(IEnumerable<string> keys) => Store.Many(keys);

    public Dictionary<string, object?> GetMultiple(IEnumerable<string> keys, object? fallback = null)
    {
        var defaults = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var key in keys) defaults[key] = fallback;
        return Many(defaults);
    }

    public bool SetMultiple(IEnumerable<KeyValuePair<string, object?>> values, TimeSpan? ttl = null)
    {
        var batch = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in values) batch[key] = value;
        return PutMany(batch, ttl);
    }

    public bool DeleteMultiple(IEnumerable<string> keys) => ForgetMany(keys);

    public Dictionary<string, object?> Many(IReadOnlyDictionary<string, object?> defaults)
    {
        var result = Many(defaults.Keys);
        foreach (var (key, fallback) in defaults)
            result[key] ??= fallback;
        return result;
    }

    public bool Put(string key, object? value, TimeSpan? ttl = null)
    {
        if (ttl is null) return Store.Forever(key, value);
        return ttl <= TimeSpan.Zero ? Forget(key) : Store.Put(key, value, ttl.Value);
    }

    public bool PutUntil(string key, object? value, DateTimeOffset deadline) =>
        Put(key, value, Store.DurationUntil(deadline));

    public bool PutMany(IReadOnlyDictionary<string, object?> values, TimeSpan? ttl = null) =>
        ttl <= TimeSpan.Zero ? ForgetMany(values.Keys) : Store.PutMany(values, ttl ?? TimeSpan.Zero);

    public bool PutManyUntil(IReadOnlyDictionary<string, object?> values, DateTimeOffset deadline) =>
        PutMany(values, Store.DurationUntil(deadline));

    public bool Add(string key, object? value, TimeSpan? ttl = null) =>
        !(ttl <= TimeSpan.Zero) && Store.TryAdd(key, value, ttl ?? TimeSpan.Zero);

    public bool AddUntil(string key, object? value, DateTimeOffset deadline) =>
        Add(key, value, Store.DurationUntil(deadline));

    public bool Touch(string key, TimeSpan ttl) =>
        ttl <= TimeSpan.Zero ? Forget(key) : Store.Touch(key, ttl);

    public bool TouchUntil(string key, DateTimeOffset deadline) => Touch(key, Store.DurationUntil(deadline));

    public object? Pull(string key, object? fallback = null) => Store.Take(key) ?? fallback;
    public bool Forget(string key) => Store.Forget(key);

    public bool Clear() => Store.Flush();
    public bool SupportsFlushingLocks => true;
    public bool FlushLocks() => Store.FlushLocks();

    public bool ForgetMany(IEnumerable<string> keys)
    {
        var removedAll = true;
        foreach (var key in keys) removedAll &= Forget(key);
        return removedAll;
    }

    public (object? Value, bool WasCached) RememberWithWarmth(string key, TimeSpan? ttl, Func<object?> factory) =>
        RememberWithWarmth(key, factory, _ => ttl);

    public (object? Value, bool WasCached) RememberWithWarmth(string key, Func<object?> factory, Func<object?, TimeSpan?> lifetime)
    {
        if (Store.Get(key) is { } cached) return (cached, true);
        var value = factory();
        Put(key, value, lifetime(value));
        return (value, false);
    }

    public object? Remember(string key, TimeSpan ttl, Func<object?> factory) =>
        RememberWithWarmth(key, ttl, factory).Value;

    public object? Remember(string key, Func<object?> factory, Func<object?, TimeSpan?> lifetime) =>
        RememberWithWarmth(key, factory, lifetime).Value;

    public object? RememberForever(string key, Func<object?> factory) =>
        RememberWithWarmth(key, null, factory).Value;
}
