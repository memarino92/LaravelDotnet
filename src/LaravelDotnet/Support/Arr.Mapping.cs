namespace LaravelDotnet.Support;

public static partial class Arr
{
    public static Dictionary<string, object?> PrependKeysWith(object items, string prefix) =>
        Entries(items).ToDictionary(entry => prefix + entry.Key, entry => Copy(entry.Value), StringComparer.Ordinal);

    public static Dictionary<string, Dictionary<string, object?>> Select(object items, params string[]? keys)
    {
        var rows = new Dictionary<string, Dictionary<string, object?>>(StringComparer.Ordinal);
        foreach (var (key, item) in Entries(items))
        {
            var selected = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (var field in keys ?? [])
            {
                if (Accessible(item))
                {
                    if (TryKey(item, field, out var value)) selected[field] = Copy(value);
                }
                else if (item is not null && item is not string && !item.GetType().IsValueType)
                {
                    const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
                    var property = item.GetType().GetProperty(field, flags);
                    var value = property is { GetMethod.IsPublic: true } && property.GetIndexParameters().Length == 0
                        ? property.GetValue(item) : item.GetType().GetField(field, flags)?.GetValue(item);
                    if (value is not null) selected[field] = Copy(value);
                }
            }
            rows.Add(key, selected);
        }
        return rows;
    }

    public static Dictionary<string, TResult> MapSpread<TResult>(object items, Func<IReadOnlyList<object?>, TResult> selector) =>
        Map(items, (chunk, key) =>
        {
            if (chunk is not object?[] values)
                throw new ArgumentException("Each spread row must be an indexed list.", nameof(items));
            return selector([.. values, key]);
        });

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
