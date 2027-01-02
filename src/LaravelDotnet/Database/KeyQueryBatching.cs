namespace LaravelDotnet.Database;

internal static class KeyQueryBatching
{
    internal static bool Chunk<T>(int count, long? remaining, Func<object?, long, int, IReadOnlyList<T>> read,
        Func<T, object?> getKey, string alias, Func<IReadOnlyList<T>, int, bool> callback)
    {
        object? last = null; var page = 1;
        while (true)
        {
            var size = remaining.HasValue ? Math.Min(count, remaining.Value) : count;
            var items = read(last, size, page); // Cloning (including callbacks) precedes the zero-size guard.
            if (size == 0 || items.Count == 0) return true;
            var returned = items.Count;
            if (remaining.HasValue) remaining = Math.Max(remaining.Value - returned, 0);
            if (!callback(items, page)) return false;
            last = getKey(items[^1]) ?? throw MissingKey("chunkById", alias);
            items = Array.Empty<T>();
            if (returned != count) return true;
            page = checked(page + 1);
        }
    }

    internal static IEnumerable<T> Lazy<T>(int count, long? remaining, Func<object?, long, int, IReadOnlyList<T>> read, Func<T, object?> getKey, string alias)
    {
        object? last = null; var page = 1;
        while (true)
        {
            var size = remaining.HasValue ? Math.Min(count, remaining.Value) : count;
            var items = read(last, size, page);
            if (size == 0) yield break;
            var returned = items.Count;
            try
            {
                for (var index = 0; index < returned; index++) yield return items[index];
                if (remaining.HasValue) remaining = Math.Max(remaining.Value - returned, 0);
                if (returned < count) yield break;
                last = getKey(items[^1]) ?? throw MissingKey("lazyById", alias);
            }
            finally { items = Array.Empty<T>(); }
            page = checked(page + 1);
        }
    }

    private static InvalidOperationException MissingKey(string operation, string alias) =>
        new($"The {operation} operation was aborted because the [{alias}] column is not present in the query result.");
}
