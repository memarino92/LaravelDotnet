using LaravelDotnet.Support;

namespace LaravelDotnet.Http;

public sealed partial class RequestInput
{
    public T? Enum<T>(string key, T? fallback = null) where T : struct, Enum =>
        Enum(key, typeof(T), fallback) is T parsed ? parsed : null;

    public T? Enum<T>(string key, Func<T?> fallback) where T : struct, Enum => Enum<T>(key) ?? fallback();

    public object? Enum(string key, Type enumType, object? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(enumType);
        var value = EnumScalar(Input(key));
        return (Arr.IsEmptyField(value) || !enumType.IsEnum ? null : DataEnums.Read(enumType, value)) ?? (fallback is Func<object?> factory ? factory() : fallback);
    }

    public Dictionary<string, T> Enums<T>(string key) where T : struct, Enum =>
        Enums(key, typeof(T)).ToDictionary(entry => entry.Key, entry => (T)(object)entry.Value, StringComparer.Ordinal);

    public Dictionary<string, Enum> Enums(string key, Type enumType)
    {
        ArgumentNullException.ThrowIfNull(enumType);
        var result = new Dictionary<string, Enum>(StringComparer.Ordinal);
        if (!enumType.IsEnum || Arr.IsEmptyField(EnumScalar(Input(key)))) return result;
        foreach (var (index, item) in Array(key))
            if (DataEnums.Read(enumType, EnumScalar(item)) is { } parsed) result[index] = parsed;
        return result;
    }

    private static object? EnumScalar(object? value) => value is byte[] bytes ? System.Text.Encoding.Latin1.GetString(bytes) : value;

    public object? WhenEnum<T>(string key, Func<T, object?> callback, Func<object?>? fallback = null) where T : struct, Enum
    {
        if (Enum<T>(key) is not { } parsed) return fallback is null ? this : fallback();
        var result = callback(parsed);
        return Arr.Truthy(result) ? result : this;
    }

    public object? WhenEnum(string key, Type enumType, Func<Enum, object?> callback, Func<object?>? fallback = null)
    {
        if (Enum(key, enumType) is not Enum parsed) return fallback is null ? this : fallback();
        var result = callback(parsed);
        return Arr.Truthy(result) ? result : this;
    }

}
