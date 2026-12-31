using System.Collections.Frozen;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace LaravelDotnet.Cache;

/// <summary>Tracks attempts and a fixed decay window in a shared cache repository.</summary>
public sealed partial class RateLimiter(CacheRepository cache)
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

    public long Hit(string key, int decaySeconds = 60) => Hit(key, (long)decaySeconds);
    public long Hit(string key, long decaySeconds) => Increment(key, decaySeconds);

    public long Increment(string key, int decaySeconds = 60, long amount = 1) => Increment(key, (long)decaySeconds, amount);

    public long Increment(string key, long decaySeconds, long amount = 1)
    {
        var clean = CleanRateLimiterKey(key);
        var ttl = TimeSpan.FromSeconds(decaySeconds);
        lock (cache.Store.SyncRoot)
        {
            cache.Add(clean + ":timer", checked(cache.Store.UtcNow.ToUnixTimeSeconds() + decaySeconds), ttl);
            var added = cache.Add(clean, 0L, ttl);
            var hits = cache.Store.Increment(clean, amount);
            if (!added && hits == amount)
                cache.Put(clean, amount, ttl);
            return hits;
        }
    }

    public long Decrement(string key, int decaySeconds = 60, long amount = 1) => Decrement(key, (long)decaySeconds, amount);
    public long Decrement(string key, long decaySeconds, long amount = 1) => Increment(key, decaySeconds, checked(-amount));

    public long Attempts(string key) => ReadCounter(CleanRateLimiterKey(key));

    public bool TooManyAttempts(string key, int maxAttempts) => TooManyAttempts(key, (long)maxAttempts);

    public bool TooManyAttempts(string key, long maxAttempts)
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

    public object? Attempt(string key, int maxAttempts, Func<object?> callback, int decaySeconds = 60) => Attempt(key, (long)maxAttempts, callback, decaySeconds);

    public object? Attempt(string key, long maxAttempts, Func<object?> callback, long decaySeconds = 60)
    {
        if (TooManyAttempts(key, maxAttempts)) return false;
        var value = callback();
        Hit(key, decaySeconds);
        return value ?? true;
    }

    public long Remaining(string key, int maxAttempts) => Remaining(key, (long)maxAttempts);
    public long Remaining(string key, long maxAttempts) => Math.Max(0, checked(maxAttempts - Attempts(key)));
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

    internal readonly record struct Window(string Key, int Limit, int Seconds, bool Deferred);
    internal readonly record struct Rejection(int Index, long RetryAfter, long ResetAt);

    internal Rejection? TryConsume(Window[] windows)
    {
        lock (cache.Store.SyncRoot)
        {
            for (var i = 0; i < windows.Length; i++)
            {
                var window = windows[i];
                if (!TooManyAttempts(window.Key, window.Limit)) continue;
                var retry = AvailableIn(window.Key);
                return new(i, retry, cache.Store.UtcNow.ToUnixTimeSeconds() + retry);
            }
            foreach (var window in windows)
                if (!window.Deferred) Hit(window.Key, window.Seconds);
            return null;
        }
    }

    private static FrozenDictionary<char, string> LoadKeyMap()
    {
        using var stream = typeof(RateLimiter).Assembly.GetManifestResourceStream("LaravelDotnet.Cache.RateLimiterKeys")!;
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.EnumerateObject().ToFrozenDictionary(p => p.Name.Single(), p => p.Value.GetString()!);
    }
}
