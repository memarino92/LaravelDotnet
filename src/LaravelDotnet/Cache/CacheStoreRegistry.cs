using System.Collections.Concurrent;

namespace LaravelDotnet.Cache;

/// <summary>Maps stable application store names to cache repositories.</summary>
public sealed class CacheStoreRegistry(CacheRepository defaultRepository)
{
    private readonly ConcurrentDictionary<string, CacheRepository> stores = new(StringComparer.Ordinal);
    public string DefaultStore { get; set; } = "array";
    public CacheRepository Store(string? name = null)
    {
        name ??= DefaultStore;
        if (stores.TryGetValue(name, out var repository)) return repository;
        if (name == "array") return defaultRepository;
        throw new KeyNotFoundException($"Cache store [{name}] is not registered.");
    }
    public CacheStoreRegistry Register(string name, CacheRepository repository)
    {
        ArgumentException.ThrowIfNullOrEmpty(name); ArgumentNullException.ThrowIfNull(repository);
        stores[name] = repository; return this;
    }
    public string? FindName(ArrayCacheStore store)
    {
        if (ReferenceEquals(Store().Store, store)) return DefaultStore;
        foreach (var entry in stores.OrderBy(entry => entry.Key, StringComparer.Ordinal))
            if (ReferenceEquals(entry.Value.Store, store)) return entry.Key;
        return ReferenceEquals(defaultRepository.Store, store) ? "array" : null;
    }
}
