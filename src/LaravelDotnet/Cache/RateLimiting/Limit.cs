using System.Globalization;
using LaravelDotnet.Support;

namespace LaravelDotnet.Cache.RateLimiting;

public class Limit
{
    public Limit() : this("", 60, 60) { }
    public Limit(object? key, long maxAttempts = 60, long decaySeconds = 60)
    { Key = key; MaxAttempts = maxAttempts; DecaySeconds = decaySeconds; }
    public object? Key { get; set; }
    public long MaxAttempts { get; set; }
    public long DecaySeconds { get; set; }
    public Delegate? AfterCallback { get; set; }
    public Delegate? ResponseCallback { get; set; }
    public static Limit PerSecond(long maxAttempts, long decaySeconds = 1) => new("", maxAttempts, decaySeconds);
    public static Limit PerMinute(long maxAttempts, long decayMinutes = 1) => new("", maxAttempts, checked(60 * decayMinutes));
    public static Limit PerMinutes(long decayMinutes, long maxAttempts) => PerMinute(maxAttempts, decayMinutes);
    public static Limit PerHour(long maxAttempts, long decayHours = 1) => new("", maxAttempts, checked(3600 * decayHours));
    public static Limit PerDay(long maxAttempts, long decayDays = 1) => new("", maxAttempts, checked(86400 * decayDays));
    public static Unlimited None() => new();
    public Limit By(object? key) { Key = key; return this; }
    public Limit After(Delegate callback) { ArgumentNullException.ThrowIfNull(callback); AfterCallback = callback; return this; }
    public Limit Response(Delegate callback) { ArgumentNullException.ThrowIfNull(callback); ResponseCallback = callback; return this; }
    public string FallbackKey() => (Arr.Truthy(Key) ? DataString.Read(Key, false) + ":" : "") + "attempts:" + MaxAttempts.ToString(CultureInfo.InvariantCulture) + ":decay:" + DecaySeconds.ToString(CultureInfo.InvariantCulture);
}

public class GlobalLimit(long maxAttempts, long decaySeconds = 60) : Limit("", maxAttempts, decaySeconds);
public sealed class Unlimited() : GlobalLimit(long.MaxValue);
