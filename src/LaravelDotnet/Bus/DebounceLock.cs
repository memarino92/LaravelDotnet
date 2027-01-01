using System.Reflection;
using System.Security.Cryptography;
using LaravelDotnet.Cache;
using LaravelDotnet.Queue;
using LaravelDotnet.Support;

namespace LaravelDotnet.Bus;

public sealed record DebounceLease(string Owner, bool MaxWaitExceeded);

/// <summary>Tracks the last submitted owner and maximum deferral window for a command key.</summary>
public sealed class DebounceLock(ArrayCacheStore store)
{
    public DebounceLease Acquire(object job, int? debounceFor = null, int? maxWait = null)
    {
        var cache = Resolve(job); var key = GetKey(job);
        var ttl = TimeSpan.FromSeconds(Math.Max((long)(debounceFor ?? GetDebounceDelay(job) ?? 0) * 10, 300));
        var owner = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(20)); cache.Put(key, owner, ttl);
        var exceeded = false; var wait = maxWait ?? GetMaxDebounceWait(job);
        if (wait is not null)
        {
            var timestampKey = key + ":first_dispatched_at"; var first = cache.Get(timestampKey); var now = cache.UtcNow.ToUnixTimeSeconds();
            if (first is null) cache.Put(timestampKey, now, ttl);
            else if (now - Convert.ToInt64(first) >= wait) { cache.Forget(timestampKey); exceeded = true; }
        }
        return new(owner, exceeded);
    }
    public string? GetCurrentOwner(object job) => Resolve(job).Get(GetKey(job)) as string;
    public void Release(object job, string owner = "")
    {
        var cache = Resolve(job); var key = GetKey(job);
        if (Arr.Truthy(owner) && !Equals(cache.Get(key), owner)) return;
        cache.Forget(key); cache.Forget(key + ":first_dispatched_at");
    }
    public void ReleaseMaxWait(object job) => Resolve(job).Forget(GetKey(job) + ":first_dispatched_at");
    public int? GetDebounceDelay(object job) => QueueConfiguration.DebounceFor(job) is { } value ? Convert.ToInt32(value) : null;
    public int? GetMaxDebounceWait(object job) => job.GetType().GetCustomAttribute<DebounceForAttribute>()?.MaxWait;
    public static string GetKey(object job)
    {
        var display = job.GetType().GetMethod("DisplayName", Type.EmptyTypes);
        var name = display is null ? job.GetType().FullName! : Str.Of(DataString.Read(UniqueLock.Value(job, "DisplayName"), false)).Hash("xxh128").Value();
        return "laravel_debounced_job:" + name + ":" + DataString.Read(UniqueLock.Value(job, "DebounceId"), false);
    }
    private ArrayCacheStore Resolve(object job) => UniqueLock.Value(job, "DebounceVia") switch
    {
        null => store, ArrayCacheStore cache => cache, CacheRepository repository => repository.Store,
        _ => throw new InvalidOperationException("DebounceVia must return a Laravel cache store or repository."),
    };
}
