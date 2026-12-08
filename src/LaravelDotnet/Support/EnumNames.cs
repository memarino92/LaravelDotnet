using System.Reflection;
using System.Text.Json.Serialization;

namespace LaravelDotnet.Support;

internal static class EnumNames<T> where T : struct, Enum
{
    internal static readonly IReadOnlyDictionary<string, T>? Names = ReadNames();
    private static readonly Dictionary<T, string>? Keys = Names?.GroupBy(pair => pair.Value)
        .ToDictionary(group => group.Key, group => group.First().Key);

    private static Dictionary<string, T>? ReadNames()
    {
        var fields = typeof(T).GetFields(BindingFlags.Public | BindingFlags.Static);
        if (!fields.Any(field => field.IsDefined(typeof(JsonStringEnumMemberNameAttribute)))) return null;
        return fields.ToDictionary(field => field.GetCustomAttribute<JsonStringEnumMemberNameAttribute>()?.Name ?? field.Name,
            field => (T)field.GetValue(null)!, StringComparer.Ordinal);
    }

    internal static string Key(T value) => Keys is null ? value.ToString("D") :
        Keys.TryGetValue(value, out var name) ? name : throw new ArgumentOutOfRangeException(nameof(value));
}
