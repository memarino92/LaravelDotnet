using System.Collections;
using System.Globalization;

namespace LaravelDotnet.Support;

public sealed class MultipleItemsFoundException(int count)
    : InvalidOperationException($"Expected one matching item, found {count}.")
{
    public int Count { get; } = count;
}

public static partial class Arr
{
    public static object? Sole(object items, Func<object?, string, bool>? predicate = null)
    {
        object? match = null;
        var count = 0;
        foreach (var (key, value) in IterableEntries(items))
        {
            if (predicate is not null && !predicate(value, key)) continue;
            if (++count == 1) match = value;
        }
        return count switch
        {
            0 => throw new KeyNotFoundException("No matching item was found."),
            1 => Copy(match),
            _ => throw new MultipleItemsFoundException(count)
        };
    }

    public static bool Every(object items, Func<object?, string, bool> predicate) =>
        IterableEntries(items).All(entry => predicate(entry.Value, entry.Key));

    public static bool Some(object items, Func<object?, string, bool> predicate) =>
        IterableEntries(items).Any(entry => predicate(entry.Value, entry.Key));

    internal static IEnumerable<KeyValuePair<string, object?>> IterableEntries(object items) =>
        items is IEnumerable<KeyValuePair<string, object?>> pairs ? pairs :
            !Accessible(items) && items is IEnumerable sequence && items is not string
                ? sequence.Cast<object?>().Select((item, index) => KeyValuePair.Create(index.ToString(CultureInfo.InvariantCulture), item))
                : Entries(items);

    public static object? First(object items, Func<object?, string, bool>? predicate = null, object? fallback = null) =>
        Find(items, predicate, last: false, out var value) ? value : fallback;

    public static object? Last(object? items, Func<object?, string, bool>? predicate = null, object? fallback = null) =>
        Find(items, predicate, last: true, out var value) ? value : fallback;

    public static object? FirstOrElse(object items, Func<object?> fallback, Func<object?, string, bool>? predicate = null) =>
        Find(items, predicate, last: false, out var value) ? value : fallback();

    public static object? LastOrElse(object? items, Func<object?> fallback, Func<object?, string, bool>? predicate = null) =>
        Find(items, predicate, last: true, out var value) ? value : fallback();

    private static bool Find(object? items, Func<object?, string, bool>? predicate, bool last, out object? value)
    {
        value = null;
        if (items is null && last) return false;
        ArgumentNullException.ThrowIfNull(items);
        var entries = IterableEntries(items);
        foreach (var entry in last ? entries.Reverse() : entries)
        {
            if (predicate is not null && !predicate(entry.Value, entry.Key)) continue;
            value = Copy(entry.Value);
            return true;
        }
        return false;
    }
}
