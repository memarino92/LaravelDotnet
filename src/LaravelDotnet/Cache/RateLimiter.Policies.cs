using System.Collections.Concurrent;
using LaravelDotnet.Cache.RateLimiting;
using LaravelDotnet.Support;

namespace LaravelDotnet.Cache;

public delegate object? RateLimitPolicy(object? context = null);

public sealed partial class RateLimiter
{
    private readonly ConcurrentDictionary<string, RateLimitPolicy> limiters = new(StringComparer.Ordinal);
    public RateLimiter For(object? name, RateLimitPolicy callback)
    { ArgumentNullException.ThrowIfNull(callback); limiters[LimiterName(name)] = callback; return this; }
    public RateLimiter For(object? name, Func<object?> callback)
    { ArgumentNullException.ThrowIfNull(callback); return For(name, _ => callback()); }
    public RateLimiter For<T>(object? name, Func<T, object?> callback)
    { ArgumentNullException.ThrowIfNull(callback); return For(name, context => callback((T)context!)); }
    public RateLimitPolicy? Limiter(object? name)
    {
        if (!limiters.TryGetValue(LimiterName(name), out var callback)) return null;
        return context =>
        {
            var result = callback(context);
            if (result is not IEnumerable<Limit> limits) return result;
            var values = limits.ToArray();
            var duplicates = new Collection(values).Duplicates((value, _) => ((Limit)value!).Key).All().Values.ToArray();
            foreach (var limit in values)
                if (duplicates.Any(key => Arr.ValuesEqual(key, limit.Key, strict: false))) limit.Key = limit.FallbackKey();
            return values;
        };
    }
    private static string LimiterName(object? name) => DataString.Read(name is Enum member ? EnumNames.BackingValue(member) : name, strict: false)!;
}
