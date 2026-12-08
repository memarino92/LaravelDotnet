using LaravelDotnet.Support;

namespace LaravelDotnet.Cache;

public sealed partial class CacheRepository
{
    public object? Get<T>(T key, object? fallback = null) where T : struct, Enum => Get(EnumNames<T>.Key(key), fallback);
    public bool Put<T>(T key, object? value, TimeSpan? ttl = null) where T : struct, Enum => Put(EnumNames<T>.Key(key), value, ttl);
    public bool Touch<T>(T key, TimeSpan ttl) where T : struct, Enum => Touch(EnumNames<T>.Key(key), ttl);

    public string String<T>(T key, string? fallback = null) where T : struct, Enum => String(EnumNames<T>.Key(key), fallback);
    public bool Boolean<T>(T key, bool? fallback = null) where T : struct, Enum => Boolean(EnumNames<T>.Key(key), fallback);
    public long Integer<T>(T key, long? fallback = null) where T : struct, Enum => Integer(EnumNames<T>.Key(key), fallback);
    public double Float<T>(T key, double? fallback = null) where T : struct, Enum => Float(EnumNames<T>.Key(key), fallback);
    public Dictionary<string, object?> Array<T>(T key, object? fallback = null) where T : struct, Enum =>
        Array(EnumNames<T>.Key(key), fallback);
}
