using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace LaravelDotnet.Cache;

/// <summary>Tracks attempts and a fixed decay window in a shared cache repository.</summary>
public sealed class RateLimiter(CacheRepository cache)
{
    private static readonly FrozenDictionary<char, string> KeyMap = LoadKeyMap();
    private readonly CacheRepository cache = cache ?? throw new ArgumentNullException(nameof(cache));

    public static string CleanRateLimiterKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        StringBuilder? mapped = null;
        for (var i = 0; i < key.Length; i++)
        {
            if (KeyMap.TryGetValue(key[i], out var replacement))
            {
                mapped ??= new StringBuilder(key.Length).Append(key, 0, i);
                mapped.Append(replacement);
            }
            else mapped?.Append(key[i]);
        }
        return mapped?.ToString() ?? key;
    }

    public long Hit(string key, int decaySeconds = 60) => Increment(key, decaySeconds);

    public long Increment(string key, int decaySeconds = 60, long amount = 1)
    {
        var clean = CleanRateLimiterKey(key);
        var ttl = TimeSpan.FromSeconds(decaySeconds);
        lock (cache.Store.SyncRoot)
        {
            cache.Add(clean + ":timer", cache.Store.UtcNow.ToUnixTimeSeconds() + decaySeconds, ttl);
            var added = cache.Add(clean, 0L, ttl);
            var hits = cache.Store.Increment(clean, amount);
            if (!added && hits == amount)
                cache.Put(clean, amount, ttl);
            return hits;
        }
    }

    public long Decrement(string key, int decaySeconds = 60, long amount = 1) =>
        Increment(key, decaySeconds, checked(-amount));

    public long Attempts(string key) => ReadCounter(CleanRateLimiterKey(key));

    public bool TooManyAttempts(string key, int maxAttempts)
    {
        var clean = CleanRateLimiterKey(key);
        lock (cache.Store.SyncRoot)
        {
            if (ReadCounter(clean) < maxAttempts) return false;
            if (cache.Has(clean + ":timer")) return true;
            cache.Forget(clean);
            return false;
        }
    }

    public object? Attempt(string key, int maxAttempts, Func<object?> callback, int decaySeconds = 60)
    {
        if (TooManyAttempts(key, maxAttempts)) return false;
        var value = callback();
        Hit(key, decaySeconds);
        return value ?? true;
    }

    public long Remaining(string key, int maxAttempts) => Math.Max(0, checked(maxAttempts - Attempts(key)));
    public bool ResetAttempts(string key) => cache.Forget(CleanRateLimiterKey(key));

    public long AvailableIn(string key)
    {
        var timer = cache.Get(CleanRateLimiterKey(key) + ":timer");
        return timer is null ? 0 : Math.Max(0, Convert.ToInt64(timer, CultureInfo.InvariantCulture) - cache.Store.UtcNow.ToUnixTimeSeconds());
    }

    public void Clear(string key)
    {
        var clean = CleanRateLimiterKey(key);
        lock (cache.Store.SyncRoot)
        {
            cache.Forget(clean);
            cache.Forget(clean + ":timer");
        }
    }

    private long ReadCounter(string clean) => Convert.ToInt64(cache.Get(clean), CultureInfo.InvariantCulture);

    internal (int Limit, long Remaining, long? RetryAfter, long? ResetAt) Consume(
        (string Key, int Limit, int Seconds)[] windows)
    {
        lock (cache.Store.SyncRoot)
        {
            foreach (var (key, limit, _) in windows)
            {
                if (!TooManyAttempts(key, limit)) continue;
                var retry = AvailableIn(key);
                return (limit, 0, retry, cache.Store.UtcNow.ToUnixTimeSeconds() + retry);
            }

            var limiting = (Limit: windows[0].Limit, Remaining: long.MaxValue);
            foreach (var (key, limit, seconds) in windows)
            {
                var remaining = Math.Max(0, limit - Hit(key, seconds));
                if (remaining < limiting.Remaining) limiting = (limit, remaining);
            }
            return (limiting.Limit, limiting.Remaining, null, null);
        }
    }

    private static FrozenDictionary<char, string> LoadKeyMap()
    {
        using var stream = typeof(RateLimiter).Assembly.GetManifestResourceStream("LaravelDotnet.Cache.RateLimiterKeys")!;
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.EnumerateObject().ToFrozenDictionary(p => p.Name.Single(), p => p.Value.GetString()!);
    }
}
