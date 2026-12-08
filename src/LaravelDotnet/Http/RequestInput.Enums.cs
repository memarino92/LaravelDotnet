using LaravelDotnet.Support;

namespace LaravelDotnet.Http;

public sealed partial class RequestInput
{
    public T? Enum<T>(string key, T? fallback = null) where T : struct, Enum =>
        EmptyInput(key) ? fallback : EnumValues<T>.Read(Input(key)) ?? fallback;

    public T? Enum<T>(string key, Func<T?> fallback) where T : struct, Enum =>
        Enum<T>(key) ?? fallback();

    public object? WhenEnum<T>(string key, Func<T, object?> callback, Func<object?>? fallback = null) where T : struct, Enum
    {
        if (Filled(key) && EnumValues<T>.Read(Read(state.All, key.Split('.'), null)) is { } parsed)
            return CallbackResult(callback(parsed));
        return fallback is null ? this : fallback();
    }

    public Dictionary<string, T> Enums<T>(string key) where T : struct, Enum
    {
        var result = new Dictionary<string, T>(StringComparer.Ordinal);
        if (EmptyInput(key)) return result;
        foreach (var (index, value) in Array(key))
            if (EnumValues<T>.Read(value) is { } match) result[index] = match;
        return result;
    }
}
