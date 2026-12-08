using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;

namespace LaravelDotnet.Cache;

public sealed record CacheEntry(object? Value, DateTimeOffset? ExpiresAt);

/// <summary>In-process, by-reference cache storage with Laravel array-store expiration semantics.</summary>
public sealed partial class ArrayCacheStore(TimeProvider? timeProvider = null)
{
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly Lock gate = new();
    private readonly Dictionary<string, CacheEntry> entries = new(StringComparer.Ordinal);

    internal Lock SyncRoot => gate;
    internal DateTimeOffset UtcNow => clock.GetUtcNow();

    public object? Get(string key)
    {
        lock (gate)
            return LiveEntry(key, clock.GetUtcNow())?.Value;
    }

    public Dictionary<string, object?> Many(IEnumerable<string> keys)
    {
        var requested = keys.ToArray();
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        lock (gate)
        {
            var now = clock.GetUtcNow();
            foreach (var key in requested)
                result[key] = LiveEntry(key, now)?.Value;
        }
        return result;
    }

    public bool Put(string key, object? value, TimeSpan ttl)
    {
        lock (gate)
            entries[key] = new(value, ExpiresAt(clock.GetUtcNow(), ttl));
        return true;
    }

    public bool PutMany(IEnumerable<KeyValuePair<string, object?>> values, TimeSpan ttl)
    {
        var batch = values.ToArray();
        foreach (var pair in batch)
            ArgumentNullException.ThrowIfNull(pair.Key);
        lock (gate)
        {
            var expiration = ExpiresAt(clock.GetUtcNow(), ttl);
            foreach (var (key, value) in batch)
                entries[key] = new(value, expiration);
        }
        return true;
    }

    public bool Forever(string key, object? value) => Put(key, value, TimeSpan.Zero);

    internal bool TryAdd(string key, object? value, TimeSpan ttl)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            if (LiveEntry(key, now)?.Value is not null) return false;
            entries[key] = new(value, ExpiresAt(now, ttl));
            return true;
        }
    }

    internal object? Take(string key)
    {
        lock (gate)
        {
            var value = LiveEntry(key, clock.GetUtcNow())?.Value;
            entries.Remove(key);
            return value;
        }
    }

    internal TimeSpan DurationUntil(DateTimeOffset deadline)
    {
        var remaining = deadline - clock.GetUtcNow();
        return TimeSpan.FromSeconds(Math.Ceiling(remaining.TotalSeconds));
    }

    public bool Touch(string key, TimeSpan ttl)
    {
        lock (gate)
        {
            var now = clock.GetUtcNow();
            if (LiveEntry(key, now) is not { } entry)
                return false;
            entries[key] = entry with { ExpiresAt = ExpiresAt(now, ttl) };
            return true;
        }
    }

    public long Increment(string key, long amount = 1) => ChangeCounter(key, amount, subtract: false);
    public long Decrement(string key, long amount = 1) => ChangeCounter(key, amount, subtract: true);

    public bool Forget(string key)
    {
        lock (gate)
            return entries.Remove(key);
    }

    public bool Flush()
    {
        lock (gate)
            entries.Clear();
        return true;
    }

    /// <summary>Returns a snapshot of stored entries, including expiration metadata.</summary>
    public Dictionary<string, CacheEntry> All()
    {
        lock (gate)
            return new(entries, StringComparer.Ordinal);
    }

    private static DateTimeOffset? ExpiresAt(DateTimeOffset now, TimeSpan ttl) => ttl > TimeSpan.Zero ? now + ttl : null;

    private CacheEntry? LiveEntry(string key, DateTimeOffset now)
    {
        if (!entries.TryGetValue(key, out var entry))
            return null;
        if (entry.ExpiresAt is null || entry.ExpiresAt > now)
            return entry;
        entries.Remove(key);
        return null;
    }

    private long ChangeCounter(string key, long amount, bool subtract)
    {
        lock (gate)
        {
            var entry = LiveEntry(key, clock.GetUtcNow());
            var current = CounterValue(entry?.Value);
            var updated = subtract ? checked(current - amount) : checked(current + amount);
            entries[key] = new(updated, entry?.Value is null ? null : entry.ExpiresAt);
            return updated;
        }
    }

    private static long CounterValue(object? value)
    {
        if (value is string text)
        {
            // PHP integer casts accept a leading numeric portion and truncate a fraction toward zero.
            var number = NumericPrefix().Match(text);
            if (!number.Success) return 0;
            if (long.TryParse(number.ValueSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer))
                return integer;
            return checked((long)double.Parse(number.ValueSpan, NumberStyles.Float, CultureInfo.InvariantCulture));
        }
        return value switch
        {
            null => 0, bool flag => flag ? 1 : 0,
            decimal n => checked((long)n), double n => checked((long)n), float n => checked((long)n),
            byte or sbyte or short or ushort or int or uint or long or ulong => Convert.ToInt64(value, CultureInfo.InvariantCulture),
            ICollection collection => collection.Count == 0 ? 0 : 1,
            _ => 1
        };
    }

    [GeneratedRegex(@"\A[ \t\r\n\f\v]*[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?", RegexOptions.NonBacktracking)]
    private static partial Regex NumericPrefix();
}
