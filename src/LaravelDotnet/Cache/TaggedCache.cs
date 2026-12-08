using System.Security.Cryptography;
using System.Text;
using LaravelDotnet.Support;

namespace LaravelDotnet.Cache;

public sealed class TaggedCache
{
    private readonly CacheRepository repository;
    private readonly string[] tagKeys;

    internal TaggedCache(CacheRepository repository, string[] names)
    {
        this.repository = repository;
        tagKeys = names.Select(name => "tag:" + (name ?? throw new ArgumentNullException(nameof(names))) + ":key").ToArray();
    }

    public object? Get(string key, object? fallback = null)
    {
        lock (repository.Store.SyncRoot) return repository.Get(ItemKey(key), fallback);
    }

    public object? Get<T>(T key, object? fallback = null) where T : struct, Enum => Get(EnumNames<T>.Key(key), fallback);
    public bool Put<T>(T key, object? value, TimeSpan? ttl = null) where T : struct, Enum => Put(EnumNames<T>.Key(key), value, ttl);
    public long Increment<T>(T key, long amount = 1) where T : struct, Enum => Increment(EnumNames<T>.Key(key), amount);
    public long Decrement<T>(T key, long amount = 1) where T : struct, Enum => Decrement(EnumNames<T>.Key(key), amount);
    public Dictionary<string, object?> Many<T>(IEnumerable<T> keys) where T : struct, Enum =>
        Many(keys.Select(EnumNames<T>.Key));
    public Dictionary<string, object?> GetMultiple<T>(IEnumerable<T> keys, object? fallback = null) where T : struct, Enum =>
        GetMultiple(keys.Select(EnumNames<T>.Key), fallback);

    public bool Put(string key, object? value, TimeSpan? ttl = null)
    {
        lock (repository.Store.SyncRoot) return repository.Put(ItemKey(key), value, ttl);
    }

    public Dictionary<string, object?> Many(IEnumerable<string> keys) => GetMultiple(keys);

    public Dictionary<string, object?> GetMultiple(IEnumerable<string> keys, object? fallback = null)
    {
        var defaults = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var key in keys) defaults[key] = fallback;
        return Many(defaults);
    }

    public Dictionary<string, object?> Many(IReadOnlyDictionary<string, object?> defaults)
    {
        var result = new Dictionary<string, object?>(defaults, StringComparer.Ordinal);
        if (result.Count == 0) return result;
        lock (repository.Store.SyncRoot)
        {
            var prefix = NamespacePrefix();
            var stored = repository.Many(result.Keys.Select(key => prefix + key));
            foreach (var (key, value) in stored)
                if (value is not null) result[key[prefix.Length..]] = value;
        }
        return result;
    }

    public bool PutUntil(string key, object? value, DateTimeOffset deadline)
    {
        lock (repository.Store.SyncRoot) return repository.PutUntil(ItemKey(key), value, deadline);
    }

    public bool Clear()
    {
        lock (repository.Store.SyncRoot)
        {
            foreach (var tagKey in tagKeys) ResetTag(tagKey);
            return true;
        }
    }

    public long Increment(string key, long amount = 1)
    {
        lock (repository.Store.SyncRoot) return repository.Store.Increment(ItemKey(key), amount);
    }

    public long Decrement(string key, long amount = 1)
    {
        lock (repository.Store.SyncRoot) return repository.Store.Decrement(ItemKey(key), amount);
    }

    private string ResetTag(string tagKey)
    {
        var id = Guid.NewGuid().ToString("N");
        repository.Store.Forever(tagKey, id);
        return id;
    }

    private string ItemKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return NamespacePrefix() + key;
    }

    internal string NamespacePrefix()
    {
        var ids = tagKeys.Select(tagKey => repository.Get(tagKey) as string ?? ResetTag(tagKey));
        var tagNamespace = string.Join('|', ids);
        return Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(tagNamespace))) + ":";
    }
}
