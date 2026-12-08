using System.Collections;
using System.Globalization;

namespace LaravelDotnet.Support;

/// <summary>Laravel-style key lookup for dictionaries and indexed lists.</summary>
public static partial class Arr
{
    internal static bool IsEmptyField(object? value) =>
        value is null || value is string text && text.AsSpan().Trim(" \t\n\r\0\v").IsEmpty;

    public static Dictionary<string, object?> Wrap(object? value) => value switch
    {
        null => new(StringComparer.Ordinal),
        _ when Accessible(value) => CopyMap(Entries(value)),
        _ => new(StringComparer.Ordinal) { ["0"] = value }
    };

    public static bool Accessible(object? value) =>
        value is IDictionary or IList or IReadOnlyDictionary<string, object?> or IReadOnlyList<object?>;

    public static Dictionary<string, object?> Array(object? items, string? key, object? fallback = null)
    {
        var value = Get(items, key, fallback);
        return Accessible(value) ? CopyMap(Entries(value!)) : throw WrongType(key, "an array", value);
    }

    public static bool Exists(object? items, string key) => TryKey(items, key, out _);

    public static bool IsList(object items)
    {
        if (items is IList or IReadOnlyList<object?>) return true;
        var position = 0;
        foreach (var entry in Entries(items))
            if (!TryIndex(entry.Key, out var index) || index != position++) return false;
        return true;
    }

    public static bool IsAssoc(object items) => !IsList(items);

    public static bool TryGet(object? items, string? key, out object? value)
    {
        if (key is null)
        {
            value = Accessible(items) ? items : null;
            return value is not null;
        }
        if (TryKey(items, key, out value)) return true;
        if (!key.Contains('.')) return false;
        value = items;
        foreach (var part in key.Split('.'))
            if (!TryKey(value, part, out value)) return false;
        return true;
    }

    public static object? Get(object? items, string? key, object? fallback = null) =>
        TryGet(items, key, out var value) ? value : fallback;

    public static object? GetOrElse(object? items, string? key, Func<object?> fallback) =>
        TryGet(items, key, out var value) ? value : fallback();

    public static bool Has(object? items, params string[] keys) =>
        keys is { Length: > 0 } && keys.All(key => key is not null && TryGet(items, key, out _));

    public static bool HasAll(object? items, params string[] keys) => Has(items, keys);

    public static bool HasAny(object? items, params string[] keys) =>
        keys is not null && keys.Any(key => key is not null && TryGet(items, key, out _));

    internal static bool TryIndex(string key, out int index) =>
        int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out index) &&
        key == index.ToString(CultureInfo.InvariantCulture);

    internal static bool TryKey(object? items, string key, out object? value)
    {
        if (items is Collection collection) return collection.Items.TryGetValue(key, out value);
        if (items is IReadOnlyDictionary<string, object?> map) return map.TryGetValue(key, out value);
        if (items is IDictionary dictionary)
        {
            if (dictionary.Contains(key)) { value = dictionary[key]; return true; }
            if (long.TryParse(key, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
                && key == number.ToString(CultureInfo.InvariantCulture))
            {
                if (number is >= int.MinValue and <= int.MaxValue && dictionary.Contains((int)number))
                { value = dictionary[(int)number]; return true; }
                if (dictionary.Contains(number)) { value = dictionary[number]; return true; }
            }
        }
        else if (TryIndex(key, out var index))
        {
            if (items is IList list && index < list.Count) { value = list[index]; return true; }
            if (items is IReadOnlyList<object?> readOnly && index < readOnly.Count) { value = readOnly[index]; return true; }
        }
        value = null;
        return false;
    }
}
