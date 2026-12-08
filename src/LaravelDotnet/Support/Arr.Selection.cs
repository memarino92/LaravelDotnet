using System.Collections;
using System.Globalization;

namespace LaravelDotnet.Support;

public static partial class Arr
{
    public static Dictionary<string, object?> Prepend(object items, object? value)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal) { ["0"] = Copy(value) };
        var nextIndex = 1;
        foreach (var entry in Entries(items))
            result.Add(ReindexNumericKey(entry.Key, ref nextIndex), Copy(entry.Value));
        return result;
    }

    public static Dictionary<string, object?> Prepend(object items, object? value, string? key)
    {
        key ??= "";
        var result = new Dictionary<string, object?>(StringComparer.Ordinal) { [key] = Copy(value) };
        foreach (var entry in Entries(items))
            if (entry.Key != key) result.Add(entry.Key, Copy(entry.Value));
        return result;
    }

    public static Dictionary<string, object?> Reject(object items, Func<object?, string, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Where(items, (value, key) => !predicate(value, key));
    }

    public static Dictionary<string, object?> Take(object items, int limit)
    {
        var entries = Entries(items);
        var slice = limit >= 0 ? entries.Take(limit) : entries.TakeLast((int)Math.Min(-(long)limit, int.MaxValue));
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        var nextIndex = 0;
        foreach (var (key, value) in slice)
        {
            result.Add(ReindexNumericKey(key, ref nextIndex), Copy(value));
        }
        return result;
    }

    internal static string ReindexNumericKey(string key, ref int nextIndex) =>
        TryNumericKey(key, out _) ? (nextIndex++).ToString(CultureInfo.InvariantCulture) : key;

    internal static bool TryNumericKey(string key, out long index) =>
        long.TryParse(key, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out index) &&
        key == index.ToString(CultureInfo.InvariantCulture);

    public static Dictionary<string, object?> Where(object items, Func<object?, string, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return CopyMap(Entries(items).Where(pair => predicate(pair.Value, pair.Key)));
    }

    public static Dictionary<string, object?> WhereNotNull(object items) =>
        Where(items, static (value, _) => value is not null);

    public static (string[] Keys, object?[] Values) Divide(object items)
    {
        var keys = new List<string>();
        var values = new List<object?>();
        foreach (var (key, value) in Entries(items))
        {
            keys.Add(key);
            values.Add(Copy(value));
        }
        return (keys.ToArray(), values.ToArray());
    }

    public static (Dictionary<string, object?> Passed, Dictionary<string, object?> Failed) Partition(
        object items, Func<object?, string, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        var passed = new Dictionary<string, object?>(StringComparer.Ordinal);
        var failed = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in Entries(items))
        {
            var target = predicate(value, key) ? passed : failed;
            target.Add(key, Copy(value));
        }
        return (passed, failed);
    }

    public static Dictionary<string, object?> Only(object items, params string[] keys)
    {
        var selected = keys.ToHashSet(StringComparer.Ordinal);
        return CopyMap(Entries(items).Where(pair => selected.Contains(pair.Key)));
    }

    public static Dictionary<string, object?> Except(object items, params string[] keys)
    {
        var result = CopyMap(Entries(items));
        Forget(result, keys);
        return result;
    }

    public static void Forget(IDictionary<string, object?> items, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (items.Remove(key)) continue;
            var segments = key.Split('.');
            if (segments.Length > 1 && items.TryGetValue(segments[0], out var child)
                && RemovePath(child, segments.AsSpan(1), out var updated))
                items[segments[0]] = updated;
        }
    }

    public static object? Pull(IDictionary<string, object?> items, string key, object? fallback = null)
    {
        var value = Get(items, key, fallback);
        Forget(items, key);
        return value;
    }

    private static bool RemovePath(object? node, ReadOnlySpan<string> path, out object? updated)
    {
        updated = node;
        if (!TryKey(node, path[0], out var child)) return false;
        if (path.Length > 1 && !RemovePath(child, path[1..], out child)) return false;

        if (node is Collection collection)
        {
            if (path.Length == 1) collection.Items.Remove(path[0]);
            else collection.Items[path[0]] = child;
            return true;
        }

        var copy = Entries(node!).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        if (path.Length == 1) copy.Remove(path[0]);
        else copy[path[0]] = child;
        // Removing an interior list item leaves a numeric gap in a PHP array.
        var wasList = node is IList or IReadOnlyList<object?>;
        updated = wasList && (path.Length > 1 || TryIndex(path[0], out var index) && index == copy.Count)
            ? copy.Values.ToArray() : copy;
        return true;
    }
}
