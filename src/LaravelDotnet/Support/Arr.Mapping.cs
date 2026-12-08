namespace LaravelDotnet.Support;

public static partial class Arr
{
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
