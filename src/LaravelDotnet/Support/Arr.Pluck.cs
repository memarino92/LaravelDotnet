using System.Collections;

namespace LaravelDotnet.Support;

public static partial class Arr
{
    public static object?[] Pluck(object items, string? path) => PluckPath(items, path?.Split('.') ?? []);

    public static object?[] PluckPath(object items, params string[] segments) =>
        IterableEntries(items).Select(entry => Copy(ReadRowPath(entry.Value, segments, 0))).ToArray();

    public static Dictionary<string, object?> Pluck(object items, string? path, string keyPath) =>
        PluckPath(items, path?.Split('.') ?? [], keyPath.Split('.'));

    public static Dictionary<string, object?> PluckPath(object items, string[] segments, string[] keySegments)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (_, row) in IterableEntries(items))
        {
            var value = ReadRowPath(row, segments, 0);
            result[RowKey(ReadRowPath(row, keySegments, 0))] = Copy(value);
        }
        return result;
    }

    private static object? ReadRowPath(object? row, string[] segments, int start)
    {
        for (var i = start; i < segments.Length; i++)
        {
            var field = segments[i];
            if (field == "*")
            {
                if (row is not IEnumerable || row is string) return null;
                var values = IterableEntries(row).Select(entry => ReadRowPath(entry.Value, segments, i + 1)).ToArray();
                return segments.AsSpan(i + 1).Contains("*") ? Collapse(values).Values.ToArray() : values;
            }
            if (field is "{first}" or "{last}")
            {
                if (!Accessible(row)) return null;
                var entries = Entries(row!);
                field = (field == "{first}" ? entries.FirstOrDefault() : entries.LastOrDefault()).Key;
                if (field is null) return null;
            }
            else if (field is @"\*" or @"\{first}" or @"\{last}") field = field[1..];
            row = Accessible(row) ? GetField(row, field) : ObjectField(row, field);
        }
        return row;
    }
}
