using System.Security.Cryptography;
using System.Text;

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

    public bool Put(string key, object? value, TimeSpan? ttl = null)
    {
        lock (repository.Store.SyncRoot) return repository.Put(ItemKey(key), value, ttl);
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
        var ids = tagKeys.Select(tagKey => repository.Get(tagKey) as string ?? ResetTag(tagKey));
        var tagNamespace = string.Join('|', ids);
        return Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(tagNamespace))) + ":" + key;
    }
}
