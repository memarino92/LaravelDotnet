using System.Collections;
using System.Globalization;

namespace LaravelDotnet.Support;

public static partial class Arr
{
    public static Dictionary<string, object?> Collapse(IEnumerable items) => Collapse(items, preserveKeys: false);

    internal static Dictionary<string, object?> Collapse(IEnumerable items, bool preserveKeys)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        var nextIndex = 0;
        foreach (var row in IterableEntries(items))
        {
            if (row.Value is not IEnumerable nested || row.Value is string) continue;
            foreach (var (key, value) in IterableEntries(nested))
                result[preserveKeys ? key : ReindexNumericKey(key, ref nextIndex)] = Copy(value);
        }
        return result;
    }

    public static object?[][] CrossJoin(IEnumerable<IEnumerable> dimensions)
    {
        List<object?[]> products = [[]];
        foreach (var dimension in dimensions)
        {
            var values = (dimension is Collection collection ? collection.Select(pair => pair.Value) :
                Accessible(dimension) ? Entries(dimension).Select(pair => pair.Value) :
                dimension.Cast<object?>()).ToArray();
            if (values.Length == 0) return [];
            var next = new List<object?[]>();
            foreach (var product in products)
                foreach (var value in values)
                    next.Add([.. product, value]);
            products = next;
        }
        return products.ToArray();
    }

    public static object?[] Flatten(IEnumerable items, int depth = int.MaxValue)
    {
        var result = new List<object?>();
        var ancestors = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Append(items, depth <= 0 ? int.MaxValue : depth);
        return result.ToArray();

        void Append(IEnumerable current, int remaining)
        {
            if (!ancestors.Add(current)) throw new ArgumentException("Cannot flatten a cyclic collection.", nameof(items));
            var values = current is Collection collection ? collection.Select(pair => pair.Value) :
                Accessible(current) ? Entries(current).Select(pair => pair.Value) : current.Cast<object?>();
            foreach (var value in values)
            {
                if (remaining > 0 && value is IEnumerable nested && value is not string)
                    Append(nested, remaining - 1);
                else
                    result.Add(value);
            }
            ancestors.Remove(current);
        }
    }

    public static Dictionary<string, object?> Dot(object items, string prefix = "", int depth = int.MaxValue)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        var ancestors = new HashSet<object>(ReferenceEqualityComparer.Instance);
        Flatten(items, prefix, depth);
        return result;

        void Flatten(object current, string path, int remaining)
        {
            if (!ancestors.Add(current)) throw new ArgumentException("Cannot flatten a cyclic collection.", nameof(items));
            foreach (var (key, value) in Entries(current))
            {
                var name = path + key;
                if (remaining > 0 && EntryCount(value) > 0) Flatten(value!, name + ".", remaining - 1);
                else result[name] = value;
            }
            ancestors.Remove(current);
        }
    }

    public static Dictionary<string, object?> Add(object items, string key, object? value)
    {
        var result = CopyMap(Entries(items));
        if (Get(result, key) is null) SetPath(result, key, Copy(value));
        return result;
    }

    public static Dictionary<string, object?> Push(Dictionary<string, object?> items, string? key, params object?[] values)
    {
        var target = Array(items, key, System.Array.Empty<object?>());
        long? largest = null;
        foreach (var existing in target.Keys)
            if (long.TryParse(existing, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) &&
                n.ToString(CultureInfo.InvariantCulture) == existing && (largest is null || n > largest))
                largest = n;
        var appended = new List<string>(values.Length);
        foreach (var value in values)
        {
            largest = checked((largest ?? -1) + 1);
            var index = largest.Value.ToString(CultureInfo.InvariantCulture);
            target.Add(index, Copy(value));
            appended.Add(index);
        }
        if (key is null)
        {
            foreach (var index in appended) items.Add(index, target[index]);
        }
        else
        {
            var top = key.Split('.')[0];
            var updated = new Dictionary<string, object?>(StringComparer.Ordinal);
            if (items.TryGetValue(top, out var child)) updated[top] = Copy(child);
            SetPath(updated, key, IsList(target) ? target.Values.ToArray() : target);
            items[top] = updated[top];
        }
        return items;
    }

    public static Dictionary<string, object?> Undot(object items)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in Entries(items)) SetPath(result, key, Copy(value));
        return result;
    }

    private static int EntryCount(object? value) => value switch
    {
        IReadOnlyDictionary<string, object?> map => map.Count,
        IDictionary map => map.Count,
        IList list => list.Count,
        IReadOnlyList<object?> list => list.Count,
        _ => 0
    };

    internal static IEnumerable<KeyValuePair<string, object?>> Entries(object items)
    {
        if (items is IReadOnlyDictionary<string, object?> map) return map;
        if (items is IDictionary dictionary) return MapEntries(dictionary);
        if (items is IList list) return Indexed(list.Cast<object?>());
        if (items is IReadOnlyList<object?> readOnly) return Indexed(readOnly);
        throw new ArgumentException("Expected a dictionary or an indexed list.", nameof(items));

        static IEnumerable<KeyValuePair<string, object?>> MapEntries(IDictionary source)
        {
            foreach (DictionaryEntry entry in source)
                yield return KeyValuePair.Create(Convert.ToString(entry.Key, CultureInfo.InvariantCulture)!, entry.Value);
        }
        static IEnumerable<KeyValuePair<string, object?>> Indexed(IEnumerable<object?> source) =>
            source.Select((item, index) => KeyValuePair.Create(index.ToString(CultureInfo.InvariantCulture), item));
    }

    internal static Dictionary<string, object?> CopyMap(IEnumerable<KeyValuePair<string, object?>> map)
        => map.ToDictionary(pair => pair.Key, pair => Copy(pair.Value), StringComparer.Ordinal);

    internal static object? Copy(object? value)
    {
        if (value is byte[] bytes) return bytes.ToArray();
        if (value is IReadOnlyDictionary<string, object?> map)
            return CopyMap(map);
        if (value is IDictionary dictionary)
        {
            var copy = new Dictionary<string, object?>(StringComparer.Ordinal);
            foreach (DictionaryEntry entry in dictionary)
                copy.Add(Convert.ToString(entry.Key, CultureInfo.InvariantCulture)!, Copy(entry.Value));
            return copy;
        }
        if (value is IList list) return list.Cast<object?>().Select(Copy).ToArray();
        return value is IReadOnlyList<object?> readOnly ? readOnly.Select(Copy).ToArray() : value;
    }

    internal static void SetPath(Dictionary<string, object?> root, string key, object? value, bool expandWildcards = false)
    {
        ArgumentNullException.ThrowIfNull(key);
        var segments = key.Split('.');
        if (expandWildcards && segments[0] == "*")
        {
            foreach (var entry in ReplaceMap(root, segments.AsSpan(1), value)) root[entry.Key] = entry.Value;
            return;
        }
        root.TryGetValue(segments[0], out var child);
        root[segments[0]] = Replace(child, segments.AsSpan(1), value, expandWildcards);
    }

    private static Dictionary<string, object?> ReplaceMap(Dictionary<string, object?> map, ReadOnlySpan<string> rest, object? value)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var entry in map) result.Add(entry.Key, Replace(entry.Value, rest, value, true));
        return result;
    }

    // Copy only the path being edited. Readers retain a stable snapshot of the previous root.
    private static object? Replace(object? node, ReadOnlySpan<string> path, object? value, bool expandWildcards)
    {
        if (path.IsEmpty)
            return value;
        var key = path[0];
        if (expandWildcards && key == "*")
        {
            if (node is Dictionary<string, object?> children) return ReplaceMap(children, path[1..], value);
            var items = node as object?[] ?? [];
            var result = new object?[items.Length];
            for (var i = 0; i < items.Length; i++) result[i] = Replace(items[i], path[1..], value, true);
            return result;
        }
        if (node is Dictionary<string, object?> map)
        {
            map.TryGetValue(key, out var child);
            return new Dictionary<string, object?>(map, StringComparer.Ordinal) { [key] = Replace(child, path[1..], value, expandWildcards) };
        }

        var list = node as object?[] ?? [];
        if (TryIndex(key, out var index) && index <= list.Length)
        {
            var updated = new object?[Math.Max(index + 1, list.Length)];
            list.CopyTo(updated, 0);
            updated[index] = Replace(updated[index], path[1..], value, expandWildcards);
            return updated;
        }

        // A sparse index or a named entry turns a list into a PHP-style associative array.
        var expanded = new Dictionary<string, object?>(StringComparer.Ordinal);
        for (var i = 0; i < list.Length; i++)
            expanded.Add(i.ToString(CultureInfo.InvariantCulture), list[i]);
        expanded[key] = Replace(null, path[1..], value, expandWildcards);
        return expanded;
    }
}
