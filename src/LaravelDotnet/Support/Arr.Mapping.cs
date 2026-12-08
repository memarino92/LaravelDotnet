using System.Globalization;

namespace LaravelDotnet.Support;

public static partial class Arr
{
    public static Dictionary<string, object?> KeyBy(object items, string path)
    {
        var segments = path.Split('.');
        return KeyBy(items, (row, _) => ReadRowPath(row, segments, 0));
    }

    private static object? ObjectField(object? item, string field, object? fallback = null)
    {
        if (item is null || item is string || item.GetType().IsValueType) return fallback;
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
        var property = item.GetType().GetProperty(field, flags);
        if (property is { GetMethod.IsPublic: true } && property.GetIndexParameters().Length == 0)
            return property.GetValue(item);
        return item.GetType().GetField(field, flags) is { } member ? member.GetValue(item) : fallback;
    }

    internal static bool HasRowPath(object? row, string[] segments)
    {
        foreach (var field in segments)
        {
            if (Accessible(row))
            {
                if (!TryKey(row, field, out row)) return false;
            }
            else
            {
                var missing = new object();
                row = ObjectField(row, field, missing);
                if (ReferenceEquals(row, missing)) return false;
            }
        }
        return true;
    }

    public static Dictionary<string, object?> KeyBy(object items, Func<object?, string, object?> selector)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (originalKey, row) in Entries(items))
        {
            var key = RowKey(selector(row, originalKey));
            result[key] = Copy(row);
        }
        return result;
    }

    internal static string RowKey(object? value) => value switch
    {
        null => "",
        bool flag => flag ? "1" : "0",
        float or double or decimal => decimal.Truncate(Convert.ToDecimal(value, CultureInfo.InvariantCulture)).ToString(CultureInfo.InvariantCulture),
        _ when Accessible(value) => throw new ArgumentException("An array cannot be used as a key."),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
    };

    public static Dictionary<string, object?> PrependKeysWith(object items, string prefix) =>
        Entries(items).ToDictionary(entry => prefix + entry.Key, entry => Copy(entry.Value), StringComparer.Ordinal);

    public static Dictionary<string, Dictionary<string, object?>> Select(object items, params string[]? keys)
    {
        var rows = new Dictionary<string, Dictionary<string, object?>>(StringComparer.Ordinal);
        foreach (var (key, item) in Entries(items))
            rows.Add(key, SelectRow(item, keys ?? []));
        return rows;
    }

    internal static Dictionary<string, object?> SelectRow(object? item, string[] fields)
    {
        var selected = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var field in fields)
        {
            if (Accessible(item) || item is Collection)
            {
                if (TryKey(item, field, out var value)) selected[field] = Copy(value);
            }
            else if (item is not null && item is not string && !item.GetType().IsValueType)
            {
                var value = ObjectField(item, field);
                if (value is not null) selected[field] = Copy(value);
            }
        }
        return selected;
    }

    public static Dictionary<string, TResult> MapSpread<TResult>(object items, Func<IReadOnlyList<object?>, TResult> selector) =>
        Map(items, (chunk, key) => selector(SpreadArguments(chunk, key)));

    internal static object?[] SpreadArguments(object? chunk, string key) => chunk switch
    {
        object?[] values => [.. values, key],
        Collection collection => [.. collection.Select(pair => pair.Value), key],
        _ => throw new ArgumentException("Each spread row must be an indexed list or collection.", nameof(chunk))
    };

    public static Dictionary<string, TResult> Map<TResult>(object items, Func<object?, TResult> selector) =>
        Map(items, (value, _) => selector(value));

    public static Dictionary<string, TResult> Map<TResult>(object items, Func<object?, string, TResult> selector) =>
        Entries(items).ToDictionary(entry => entry.Key, entry => selector(Copy(entry.Value), entry.Key), StringComparer.Ordinal);

    public static Dictionary<string, TResult> MapWithKeys<TResult>(object items,
        Func<object?, IEnumerable<KeyValuePair<string, TResult>>> selector) =>
        MapWithKeys(items, (value, _) => selector(value));

    public static Dictionary<string, TResult> MapWithKeys<TResult>(object items,
        Func<object?, string, IEnumerable<KeyValuePair<string, TResult>>> selector)
    {
        var result = new Dictionary<string, TResult>(StringComparer.Ordinal);
        foreach (var (key, value) in Entries(items))
            foreach (var pair in selector(Copy(value), key))
                result[pair.Key] = pair.Value;
        return result;
    }
}
