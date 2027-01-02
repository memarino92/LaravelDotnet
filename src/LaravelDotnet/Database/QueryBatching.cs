namespace LaravelDotnet.Database;

internal static class QueryBatching
{
    internal static bool Chunk<T>(int count, long skip, long? remaining, Func<long, long, IReadOnlyList<T>> read, Func<IReadOnlyList<T>, int, bool> callback)
    {
        var page = 1;
        while (true)
        {
            var size = remaining.HasValue ? Math.Min(count, remaining.Value) : count;
            if (size == 0) return true;
            var items = read(checked(((long)page - 1) * count + skip), size);
            var returned = items.Count;
            if (returned == 0) return true;
            if (remaining.HasValue) remaining = Math.Max(remaining.Value - returned, 0);
            if (!callback(items, page)) return false;
            items = Array.Empty<T>();
            if (returned != count) return true;
            page = checked(page + 1);
        }
    }

    internal static IEnumerable<T> Lazy<T>(int count, long skip, long? remaining, Func<long, long, IReadOnlyList<T>> read)
    {
        long page = 1;
        while (true)
        {
            var size = remaining.HasValue ? Math.Min(count, remaining.Value) : count;
            if (size == 0) yield break;
            var items = read(checked((page - 1) * count + skip), size);
            var returned = items.Count;
            try { for (var index = 0; index < returned; index++) yield return items[index]; }
            finally { items = Array.Empty<T>(); }
            if (remaining.HasValue) remaining = Math.Max(remaining.Value - returned, 0);
            if (returned < count) yield break;
            page = checked(page + 1);
        }
    }
}
