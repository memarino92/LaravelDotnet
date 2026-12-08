using System.Globalization;
using System.Reflection;
using System.Text.Json.Serialization;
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

    private static class EnumValues<T> where T : struct, Enum
    {
        private static readonly Dictionary<string, T>? Names = ReadNames();

        private static Dictionary<string, T>? ReadNames()
        {
            var fields = typeof(T).GetFields(BindingFlags.Public | BindingFlags.Static);
            if (!fields.Any(field => field.IsDefined(typeof(JsonStringEnumMemberNameAttribute)))) return null;
            return fields.ToDictionary(field => field.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name ?? field.Name,
                field => (T)field.GetValue(null)!, StringComparer.Ordinal);
        }

        public static T? Read(object? value)
        {
            if (value is null || Arr.Accessible(value)) return null;
            var text = value switch
            {
                bool flag => flag ? "1" : "",
                double number => PhpNumber.FloatText(number),
                _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
            };
            if (Names is not null) return Names.TryGetValue(text, out var named) ? named : null;
            if (value is false) text = "0";
            if (!decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var numeric))
                return null;
            var integral = decimal.Truncate(numeric).ToString("0", CultureInfo.InvariantCulture);
            return System.Enum.TryParse<T>(integral, out var parsed) && System.Enum.IsDefined(parsed) ? parsed : null;
        }
    }
}
