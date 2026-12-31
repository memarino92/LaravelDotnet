namespace LaravelDotnet.Support;

public static partial class Str
{
    public static string Counted(string value, long count) => Plural(value, count, prependCount: true);

    public static string Counted<T>(string value, IEnumerable<T> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        var count = items is IReadOnlyCollection<T> collection ? collection.Count
            : items.TryGetNonEnumeratedCount(out var measured) ? measured : items.LongCount();
        return Counted(value, count);
    }
}
